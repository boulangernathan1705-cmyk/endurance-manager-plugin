// Façade : la classe passée à IDataPlugin.DataUpdate. Le plugin ne lit rien dedans (il lit la mémoire de LMU).
namespace GameReaderCommon
{
    public class GameData
    {
        public bool GameRunning { get; set; }
        public bool GameInMenu { get; set; }
        public bool GamePaused { get; set; }
        public string GameName { get; set; }
    }
}
