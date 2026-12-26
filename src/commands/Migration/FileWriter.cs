// How the migration writes the pilot's files, and what it says when Windows refuses (0.4.17, incident of 08/12/2026:
// « Impossible de supprimer le fichier à remplacer » = ReplaceFile's error 1175 on a real PC, cause not provable afterwards).
// - Before any change (Preflight): each file to change is opened for writing, its attributes read, the right to delete
//   it (needed by File.Replace) and to create a file in its folder tested. A file Windows refuses, or one another program
//   holds open (named through the Restart Manager), stops the migration before the first write (code 1), with the reason.
// - Each write (Replace): a full temporary copy next to the file, then File.Replace with a side name, so that every
//   failure state Windows documents (1175, 1176, 1177) leaves the original in place or puts it back. Transient failures
//   (antivirus or indexer reading the file, sharing violation) are tried again a limited number of times, each time
//   after checking again that SimHub and Stream Deck are closed and that the file is still exactly the one saved.
// - When the replace keeps failing but the file itself can be opened alone for writing (no other program holds it), the
//   content is written in place through that exclusive handle and read back. The original is never deleted to get
//   around a failed replace: it stays in place until overwritten, and its copy, checked by SHA-256, is in the backup.
//   A cut in the middle of that write is undone by the journal like any other (Migrator.Recover).
// - A read-only file is written with the attribute lifted for the write only, then the original attributes are put back
//   and checked (the journal keeps them for the restore).
// - Any failure carries a FileFailure: file, operation, exception, HRESULT and Windows code, attributes, every attempt,
//   SimHub and Stream Deck processes, programs holding the file; Migrator adds the restore result.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace EnduranceManager.Commands.Migration;

public sealed class WriteAttempt
{
	public int N;

	public string Route;

	public string Exception;

	public string HResult;

	public int Win32;

	public string Message;
}

public sealed class FileFailure
{
	public string File;

	public string Operation;

	public string Exception;

	public string HResult;

	public int Win32;

	public string Message;

	public string Attributes;

	public int Attempts;

	public List<WriteAttempt> Tries = new List<WriteAttempt>();

	public string Processes;

	public List<string> Lockers = new List<string>();

	public string Restore;

	// Lines for the console window and the support (rapport.json has the same, as fields).
	public IEnumerable<string> Lines()
	{
		yield return "Fichier : " + File;
		yield return "Opération : " + Operation;
		yield return "Erreur : " + Exception + (Win32 != 0 ? " · code Windows " + Win32 + " (" + FileWriter.Win32Name(Win32) + ")" : "") + (HResult != null ? " · HRESULT " + HResult : "") + " · " + Message;
		yield return "Attributs : " + (Attributes ?? "inconnus") + " · tentatives : " + Attempts;
		yield return "Programmes : " + (Processes ?? "inconnus") + (Lockers.Count > 0 ? " · fichier ouvert par : " + string.Join(", ", Lockers) : "");
		if (Restore != null) yield return "Restauration : " + Restore;
	}
}

public sealed class FileOperationException : MigrationException
{
	public readonly FileFailure Failure;

	public FileOperationException(FileFailure failure, Exception inner = null)
		: base(failure.Operation + " impossible : " + failure.File + " (" + failure.Message + ")", inner) => Failure = failure;
}

public static class FileWriter
{
	// Attempts on the replace route, then on the in-place route; waits 150, 300, 600, 1200, 2400 ms (about 5 s).
	public static int ReplaceAttempts = 6;

	public static int InPlaceAttempts = 3;

	public static Func<int, int> Delay = n => 150 << Math.Min(n - 1, 5);

	// Tests only: called before each replace (path, attempt) and each in-place write, to fail them like Windows would.
	public static Action<string, int> ReplaceHook;

	public static Action<string> InPlaceHook;

	public static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;

	// Replaces the content of an existing file, checked to the byte. expected: the hash the file must still have before
	// each attempt (null during a restore: whatever is there is replaced by the backup). guard: throws when SimHub or
	// Stream Deck came back. inPlaceFirst: the preflight found no right to replace (delete) the file or no right to create
	// the temporary copy in its folder, but the right to write it. Returns the route that worked, for the journal.
	public static string Replace(string path, byte[] content, string expected, string operation, Action guard, Action<string> log, bool inPlaceFirst = false)
	{
		var tries = new List<WriteAttempt>();
		FileAttributes original = File.GetAttributes(path);
		bool readOnly = (original & FileAttributes.ReadOnly) != 0;
		string route = null;
		try
		{
			if (readOnly)
			{
				File.SetAttributes(path, original & ~FileAttributes.ReadOnly);
				log?.Invoke("Lecture seule levée le temps de l'écriture : " + path);
			}
			if (!inPlaceFirst)
				for (int n = 1; n <= ReplaceAttempts && route == null; n++)
				{
					guard?.Invoke();
					Expect(path, expected);
					try
					{
						ReplaceOnce(path, content, n);
						route = n == 1 ? "remplacement" : "remplacement (" + n + " essais)";
					}
					catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
					{
						tries.Add(Attempt(n, "remplacement", e));
						log?.Invoke("Essai " + n + " (remplacement) refusé : " + Describe(e) + " · " + path);
						if (n < ReplaceAttempts) Thread.Sleep(Delay(n));
					}
				}
			for (int n = 1; n <= InPlaceAttempts && route == null; n++)
			{
				guard?.Invoke();
				try
				{
					InPlace(path, content, expected);
					route = "écriture sur place" + (tries.Count > 0 ? " après " + tries.Count + " refus du remplacement" : "");
				}
				catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
				{
					tries.Add(Attempt(tries.Count + 1, "sur place", e));
					log?.Invoke("Essai " + (tries.Count) + " (sur place) refusé : " + Describe(e) + " · " + path);
					if (n < InPlaceAttempts) Thread.Sleep(Delay(n));
				}
			}
			if (route == null) throw new FileOperationException(Failure(path, operation, tries, original));
		}
		finally
		{
			if (readOnly && File.Exists(path)) File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
		}
		if (readOnly && (File.GetAttributes(path) & FileAttributes.ReadOnly) == 0) throw new MigrationException("Attribut lecture seule non remis : " + path);
		if (tries.Count > 0) log?.Invoke("Écrit par " + route + " : " + path);
		return route;
	}

	// The file's content must still be the one saved before the migration: anything else means another program changed
	// it, and nothing is written over that.
	static void Expect(string path, string expected)
	{
		if (expected == null) return;
		if (!File.Exists(path)) throw new MigrationException("Fichier disparu pendant la migration : " + path);
		if (Migrator.Hash(File.ReadAllBytes(path)) != expected) throw new MigrationException("Fichier modifié pendant la migration : " + path);
	}

	// One File.Replace with a side name: Windows keeps the original under one of the two names whatever happens.
	static void ReplaceOnce(string path, byte[] content, int attempt)
	{
		string id = Guid.NewGuid().ToString("N");
		string temp = path + ".em-" + id + ".tmp", side = path + ".em-" + id + ".avant";
		try
		{
			using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(content, 0, content.Length); stream.Flush(true); }
			ReplaceHook?.Invoke(path, attempt);
			File.Replace(temp, path, side);
		}
		catch
		{
			// 1177: the original stayed under the side name and nothing is at its own name: it goes back, checked.
			if (!File.Exists(path) && File.Exists(side)) File.Move(side, path);
			throw;
		}
		finally
		{
			TryDelete(temp);
		}
		// Replaced: the side copy is the original content (also in the backup, checked): taken away, tried a few times.
		for (int n = 0; n < 5 && File.Exists(side); n++)
		{
			if (TryDelete(side)) break;
			Thread.Sleep(100 << n);
		}
		if (!File.ReadAllBytes(path).SequenceEqual(content)) throw new IOException("relecture différente après remplacement");
	}

	// Only through a handle no other program shares: nobody can read a half-written file meanwhile.
	static void InPlace(string path, byte[] content, string expected)
	{
		using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
		{
			InPlaceHook?.Invoke(path);
			if (expected != null && Migrator.Hash(ReadAll(stream)) != expected) throw new MigrationException("Fichier modifié pendant la migration : " + path);
			stream.Position = 0;
			stream.Write(content, 0, content.Length);
			stream.SetLength(content.Length);
			stream.Flush(true);
			stream.Position = 0;
			if (!ReadAll(stream).SequenceEqual(content)) throw new IOException("relecture différente après écriture sur place");
		}
	}

	static byte[] ReadAll(FileStream stream)
	{
		stream.Position = 0;
		var memory = new MemoryStream();
		stream.CopyTo(memory);
		return memory.ToArray();
	}

	// Deletes a file that is planned to go (the engine's former settings, kept in the backup): read-only lifted, transient
	// refusals tried again, every attempt reported.
	public static void Delete(string path, string expected, string operation, Action guard, Action<string> log)
	{
		var tries = new List<WriteAttempt>();
		FileAttributes original = File.GetAttributes(path);
		for (int n = 1; n <= ReplaceAttempts; n++)
		{
			guard?.Invoke();
			Expect(path, expected);
			try
			{
				if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
				File.Delete(path);
				if (!File.Exists(path)) return;
				throw new IOException("fichier encore présent après suppression");
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				tries.Add(Attempt(n, "suppression", e));
				log?.Invoke("Essai " + n + " (suppression) refusé : " + Describe(e) + " · " + path);
				if (n < ReplaceAttempts) Thread.Sleep(Delay(n));
			}
		}
		try { if (File.Exists(path)) File.SetAttributes(path, original); } catch { }
		throw new FileOperationException(Failure(path, operation, tries, original));
	}

	// A new file (the engine's settings under their new name, the marker, a backup copy): tried again when refused.
	public static void Create(string path, byte[] content, string operation, Action<string> log)
	{
		var tries = new List<WriteAttempt>();
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		for (int n = 1; n <= ReplaceAttempts; n++)
		{
			try
			{
				using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { stream.Write(content, 0, content.Length); stream.Flush(true); }
				return;
			}
			catch (Exception e) when ((e is IOException || e is UnauthorizedAccessException) && !(e is FileNotFoundException) && !(Win32Of(e) == 80 || Win32Of(e) == 183))
			{
				tries.Add(Attempt(n, "création", e));
				log?.Invoke("Essai " + n + " (création) refusé : " + Describe(e) + " · " + path);
				if (n < ReplaceAttempts) Thread.Sleep(Delay(n));
			}
		}
		throw new FileOperationException(Failure(path, operation, tries, null));
	}

	static bool TryDelete(string path)
	{
		try { if (File.Exists(path)) File.Delete(path); return !File.Exists(path); }
		catch (IOException) { return false; }
		catch (UnauthorizedAccessException) { return false; }
	}

	// ── Diagnostics ─────────────────────────────────────────────────────────────────────────────────────────────────

	public static WriteAttempt Attempt(int n, string route, Exception e) => new WriteAttempt
	{
		N = n, Route = route, Exception = e.GetType().Name, HResult = "0x" + e.HResult.ToString("X8"), Win32 = Win32Of(e), Message = e.Message,
	};

	public static FileFailure Failure(string path, string operation, List<WriteAttempt> tries, FileAttributes? original)
	{
		var last = tries.LastOrDefault();
		var failure = new FileFailure
		{
			File = path, Operation = operation, Tries = tries, Attempts = tries.Count,
			Exception = last?.Exception, HResult = last?.HResult, Win32 = last?.Win32 ?? 0, Message = last?.Message,
			Attributes = original?.ToString() ?? AttributesOf(path), Processes = Processes(), Lockers = Lockers(path),
		};
		return failure;
	}

	public static FileFailure From(Exception e, string path, string operation)
	{
		if (e is FileOperationException f) return f.Failure;
		var failure = Failure(path, operation, new List<WriteAttempt> { Attempt(1, operation, e) }, null);
		return failure;
	}

	public static string AttributesOf(string path)
	{
		try { return File.Exists(path) ? File.GetAttributes(path).ToString() : "fichier absent"; }
		catch (Exception e) { return "illisibles (" + e.Message + ")"; }
	}

	// Windows' code inside an HRESULT 0x8007xxxx (FACILITY_WIN32), else 0.
	public static int Win32Of(Exception e) => ((uint)e.HResult & 0xFFFF0000) == 0x80070000 ? e.HResult & 0xFFFF : 0;

	public static string Describe(Exception e) => e.GetType().Name + (Win32Of(e) != 0 ? " " + Win32Of(e) + " " + Win32Name(Win32Of(e)) : "") + " · " + e.Message;

	public static string Win32Name(int code) => code switch
	{
		2 => "fichier introuvable",
		3 => "dossier introuvable",
		5 => "accès refusé",
		19 => "support protégé en écriture",
		32 => "fichier utilisé par un autre programme",
		33 => "partie du fichier verrouillée",
		80 or 183 => "le fichier existe déjà",
		112 => "disque plein",
		1175 => "impossible de supprimer le fichier à remplacer",
		1176 => "impossible de renommer le fichier de remplacement",
		1177 => "impossible de déplacer le fichier de remplacement",
		1224 => "fichier ouvert en section mappée",
		_ => "voir la documentation Windows",
	};

	// The processes of one program still running. One Windows still lists after it ended (a "zombie": another program
	// keeps a handle on it) holds no file any more, Windows closed them all: left out. One that cannot be read (more
	// rights) is kept. The caller disposes them.
	public static Process[] Running(string name)
	{
		var live = new List<Process>();
		foreach (var p in Process.GetProcessesByName(name))
		{
			bool ended = false;
			try { ended = p.HasExited; }
			catch (InvalidOperationException) { ended = true; }
			catch (System.ComponentModel.Win32Exception) { }
			if (ended) p.Dispose(); else live.Add(p);
		}
		return live.ToArray();
	}

	// SimHub and Stream Deck as Windows sees them now: PID and session of each process.
	public static string Processes()
	{
		var parts = new List<string>();
		foreach (string name in new[] { "SimHubWPF", "StreamDeck" })
		{
			Process[] running;
			try { running = Running(name); }
			catch (Exception e) { parts.Add(name + " : illisible (" + e.Message + ")"); continue; }
			try { parts.Add(name + " : " + (running.Length == 0 ? "fermé" : string.Join(", ", running.Select(p => "PID " + p.Id + Session(p))))); }
			finally { foreach (var p in running) p.Dispose(); }
		}
		return string.Join(" ; ", parts);
	}

	static string Session(Process p)
	{
		try { return " (session " + p.SessionId + ")"; } catch { return ""; }
	}

	// The programs holding a file open, by Windows' Restart Manager (the API installers use to name them). Read only:
	// nothing is closed or restarted through it. Empty outside Windows or when Windows cannot tell.
	public static List<string> Lockers(string path)
	{
		var list = new List<string>();
		if (!IsWindows || string.IsNullOrEmpty(path) || !File.Exists(path)) return list;
		try
		{
			if (RmStartSession(out uint session, 0, Guid.NewGuid().ToString()) != 0) return list;
			try
			{
				if (RmRegisterResources(session, 1, new[] { path }, 0, null, 0, null) != 0) return list;
				uint needed = 0, count = 0, reasons = 0;
				int result = RmGetList(session, out needed, ref count, null, ref reasons);
				if (result == 234 && needed > 0)
				{
					var info = new RM_PROCESS_INFO[needed];
					count = needed;
					if (RmGetList(session, out needed, ref count, info, ref reasons) == 0)
						for (int i = 0; i < count; i++) list.Add(info[i].strAppName + " (PID " + info[i].Process.dwProcessId + ")");
				}
			}
			finally { RmEndSession(session); }
		}
		catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is ExternalException) { }
		return list;
	}

	// Whether this process may delete (or File.Replace) the file: opens it with DELETE access only, shared with everyone.
	// null: not known (not Windows). false with code 5: the rights refuse it; 32: another program holds it without sharing.
	public static bool? CanDelete(string path, out int error)
	{
		error = 0;
		if (!IsWindows) return null;
		const uint DELETE = 0x00010000, FILE_READ_ATTRIBUTES = 0x80, SHARE_ALL = 7, OPEN_EXISTING = 3, BACKUP_SEMANTICS = 0x02000000;
		var handle = CreateFileW(path, DELETE | FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, BACKUP_SEMANTICS, IntPtr.Zero);
		if (handle == new IntPtr(-1)) { error = Marshal.GetLastWin32Error(); return false; }
		CloseHandle(handle);
		return true;
	}

	// Whether a new file can be written in this folder (the temporary copy of File.Replace, a new settings file).
	public static bool CanCreateIn(string folder, out string error)
	{
		error = null;
		string probe = Path.Combine(folder, ".em-essai-" + Guid.NewGuid().ToString("N") + ".tmp");
		try
		{
			using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
			return true;
		}
		catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { error = Describe(e); return false; }
		finally { TryDelete(probe); }
	}

	[StructLayout(LayoutKind.Sequential)]
	struct RM_UNIQUE_PROCESS
	{
		public int dwProcessId;
		public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	struct RM_PROCESS_INFO
	{
		public RM_UNIQUE_PROCESS Process;
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
		public int ApplicationType;
		public uint AppStatus;
		public uint TSSessionId;
		[MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
	}

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

	[DllImport("rstrtmgr.dll")]
	static extern int RmEndSession(uint pSessionHandle);

	[DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
	static extern int RmRegisterResources(uint pSessionHandle, uint nFiles, string[] rgsFilenames, uint nApplications, RM_UNIQUE_PROCESS[] rgApplications, uint nServices, string[] rgsServiceNames);

	[DllImport("rstrtmgr.dll")]
	static extern int RmGetList(uint dwSessionHandle, out uint pnProcInfoNeeded, ref uint pnProcInfo, [In, Out] RM_PROCESS_INFO[] rgAffectedApps, ref uint lpdwRebootReasons);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

	[DllImport("kernel32.dll", SetLastError = true)]
	static extern bool CloseHandle(IntPtr handle);
}
