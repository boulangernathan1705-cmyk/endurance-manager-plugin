#!/usr/bin/env python3
"""Vérifie les positions lues dans la mémoire LMU_Data contre l'en-tête officiel de LMU.

Usage : python3 tools/lmu/verifier-offsets.py <dossier SharedMemoryInterface>

Le dossier vient du jeu (<LMU>\\Support\\SharedMemoryInterface). Il n'est pas dans le dépôt : sa licence interdit de le
redistribuer. Le script le compile avec clang (cible Windows x64, comme le jeu), sans rien y changer, lit la disposition
des structures, puis compare les constantes de LmuMemory (src/Live.cs) et chaque lecture « b, x + n » de src/ à un
champ qui commence à cette position. Code de sortie 0 si tout correspond, 1 sinon. Voir docs/telemetrie-lmu.md.
"""
import glob, os, re, shutil, subprocess, sys, tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

STUBS = {
    'windows.h': '#pragma once\ntypedef void* HANDLE; typedef void* HWND; typedef unsigned long DWORD; typedef long LONG;\n#define MAX_PATH 260\n',
    'cmath': '#pragma once\n#include <math.h>\n',
    'math.h': '#pragma once\ntypedef float float_t; double sqrt(double);\n',
    'stdint.h': '#pragma once\ntypedef unsigned char uint8_t; typedef unsigned short uint16_t; typedef unsigned int uint32_t;'
                ' typedef unsigned long long uint64_t; typedef signed char int8_t; typedef short int16_t; typedef int int32_t;'
                ' typedef long long int64_t;\n',
    'stddef.h': '#pragma once\ntypedef unsigned long long size_t;\n',
}


# The field each read lands on, checked against the official header on 06/12/2026 (SharedMemoryInterface.hpp of
# 22/09/2026): a game update that moves a field under one of these positions is caught by name, not only by position.
# Regenerate only after checking each change: --noms prints the current list.
NAMES = {
    ('ScoringInfoV01', 64): 'mSession',
    ('ScoringInfoV01', 68): 'mCurrentET',
    ('ScoringInfoV01', 76): 'mEndET',
    ('ScoringInfoV01', 84): 'mMaxLaps',
    ('ScoringInfoV01', 88): 'mLapDist',
    ('ScoringInfoV01', 104): 'mNumVehicles',
    ('ScoringInfoV01', 108): 'mGamePhase',
    ('ScoringInfoV01', 109): 'mYellowFlagState',
    ('ScoringInfoV01', 113): 'mStartLight',
    ('ScoringInfoV01', 114): 'mNumRedLights',
    ('ScoringInfoV01', 115): 'mInRealtime',
    ('ScoringInfoV01', 220): 'mRaining',
    ('ScoringInfoV01', 228): 'mAmbientTemp',
    ('ScoringInfoV01', 236): 'mTrackTemp',
    ('ScoringInfoV01', 244): 'mWind',
    ('ScoringInfoV01', 252): 'mWind.y',
    ('ScoringInfoV01', 260): 'mWind.z',
    ('ScoringInfoV01', 268): 'mMinPathWetness',
    ('ScoringInfoV01', 276): 'mMaxPathWetness',
    ('ScoringInfoV01', 332): 'mAvgPathWetness',
    ('ScoringInfoV01', 340): 'mSessionTimeRemaining',
    ('ScoringInfoV01', 344): 'mTimeOfDay',
    ('ScoringInfoV01', 349): 'mTrackGripLevel',
    ('ScoringInfoV01', 350): 'mCloudCoverage',
    ('ScoringInfoV01', 351): 'mTrackLimitsStepsPerPenalty',
    ('ScoringInfoV01', 352): 'mTrackLimitsStepsPerPoint',
    ('SharedMemoryTelemetryData', 1): 'playerVehicleIdx',
    ('SharedMemoryTelemetryData', 2): 'playerHasVehicle',
    ('TelemInfoV01', 12): 'mElapsedTime',
    ('TelemInfoV01', 160): 'mPos',
    ('TelemInfoV01', 176): 'mPos.z',
    ('TelemInfoV01', 184): 'mLocalVel',
    ('TelemInfoV01', 192): 'mLocalVel.y',
    ('TelemInfoV01', 200): 'mLocalVel.z',
    ('TelemInfoV01', 352): 'mGear',
    ('TelemInfoV01', 356): 'mEngineRPM',
    ('TelemInfoV01', 364): 'mEngineWaterTemp',
    ('TelemInfoV01', 372): 'mEngineOilTemp',
    ('TelemInfoV01', 388): 'mUnfilteredThrottle',
    ('TelemInfoV01', 396): 'mUnfilteredBrake',
    ('TelemInfoV01', 404): 'mUnfilteredSteering',
    ('TelemInfoV01', 524): 'mFuel',
    ('TelemInfoV01', 532): 'mEngineMaxRPM',
    ('TelemInfoV01', 542): 'mDetached',
    ('TelemInfoV01', 552): 'mLastImpactET',
    ('TelemInfoV01', 560): 'mLastImpactMagnitude',
    ('TelemInfoV01', 592): 'mEngineTorque',
    ('TelemInfoV01', 604): 'mSpeedLimiter',
    ('TelemInfoV01', 608): 'mFuelCapacity',
    ('TelemInfoV01', 620): 'mFrontTireCompoundName',
    ('TelemInfoV01', 638): 'mRearTireCompoundName',
    ('TelemInfoV01', 656): 'mSpeedLimiterAvailable',
    ('TelemInfoV01', 657): 'mAntiStallActivated',
    ('TelemInfoV01', 664): 'mRearBrakeBias',
    ('TelemInfoV01', 672): 'mTurboBoostPressure',
    ('TelemInfoV01', 696): 'mDeltaBest',
    ('TelemInfoV01', 704): 'mBatteryChargeFraction',
    ('TelemInfoV01', 712): 'mElectricBoostMotorTorque',
    ('TelemInfoV01', 720): 'mElectricBoostMotorRPM',
    ('TelemInfoV01', 728): 'mElectricBoostMotorTemperature',
    ('TelemInfoV01', 736): 'mElectricBoostWaterTemperature',
    ('TelemInfoV01', 744): 'mElectricBoostMotorState',
    ('TelemInfoV01', 745): 'mLapInvalidated',
    ('TelemInfoV01', 746): 'mABSActive',
    ('TelemInfoV01', 747): 'mTCActive',
    ('TelemInfoV01', 748): 'mSpeedLimiterActive',
    ('TelemInfoV01', 749): 'mWiperState',
    ('TelemInfoV01', 750): 'mTC',
    ('TelemInfoV01', 751): 'mTCMax',
    ('TelemInfoV01', 752): 'mTCSlip',
    ('TelemInfoV01', 753): 'mTCSlipMax',
    ('TelemInfoV01', 754): 'mTCCut',
    ('TelemInfoV01', 755): 'mTCCutMax',
    ('TelemInfoV01', 756): 'mABS',
    ('TelemInfoV01', 757): 'mABSMax',
    ('TelemInfoV01', 758): 'mMotorMap',
    ('TelemInfoV01', 759): 'mMotorMapMax',
    ('TelemInfoV01', 760): 'mMigration',
    ('TelemInfoV01', 761): 'mMigrationMax',
    ('TelemInfoV01', 762): 'mFrontAntiSway',
    ('TelemInfoV01', 763): 'mFrontAntiSwayMax',
    ('TelemInfoV01', 764): 'mRearAntiSway',
    ('TelemInfoV01', 765): 'mRearAntiSwayMax',
    ('TelemInfoV01', 766): 'mLiftAndCoastProgress',
    ('TelemInfoV01', 767): 'mTrackLimitsSteps',
    ('TelemInfoV01', 768): 'mRegen',
    ('TelemInfoV01', 776): 'mVirtualEnergy',
    ('TelemInfoV01', 780): 'mTimeGapCarAhead',
    ('TelemInfoV01', 784): 'mTimeGapCarBehind',
    ('TelemInfoV01', 796): 'mVehicleModel',
    ('TelemInfoV01', 826): 'mVehicleClass',
    ('TelemWheelV01', 0): 'mSuspensionDeflection',
    ('TelemWheelV01', 8): 'mRideHeight',
    ('TelemWheelV01', 24): 'mBrakeTemp',
    ('TelemWheelV01', 32): 'mBrakePressure',
    ('TelemWheelV01', 40): 'mRotation',
    ('TelemWheelV01', 72): 'mLongitudinalGroundVel',
    ('TelemWheelV01', 80): 'mCamber',
    ('TelemWheelV01', 104): 'mTireLoad',
    ('TelemWheelV01', 112): 'mGripFract',
    ('TelemWheelV01', 120): 'mPressure',
    ('TelemWheelV01', 128): 'mTemperature',
    ('TelemWheelV01', 136): 'mTemperature[1]',
    ('TelemWheelV01', 144): 'mTemperature[2]',
    ('TelemWheelV01', 152): 'mWear',
    ('TelemWheelV01', 177): 'mFlat',
    ('TelemWheelV01', 178): 'mDetached',
    ('TelemWheelV01', 179): 'mStaticUndeflectedRadius',
    ('TelemWheelV01', 204): 'mTireCarcassTemperature',
    ('TelemWheelV01', 220): 'mTireInnerLayerTemperature[1]',
    ('TelemWheelV01', 236): 'mOptimalTemp',
    ('TelemWheelV01', 240): 'mCompoundIndex',
    ('TelemWheelV01', 241): 'mCompoundType',
    ('VehicleScoringInfoV01', 4): 'mDriverName',
    ('VehicleScoringInfoV01', 36): 'mVehicleName',
    ('VehicleScoringInfoV01', 100): 'mTotalLaps',
    ('VehicleScoringInfoV01', 102): 'mSector',
    ('VehicleScoringInfoV01', 103): 'mFinishStatus',
    ('VehicleScoringInfoV01', 104): 'mLapDist',
    ('VehicleScoringInfoV01', 128): 'mBestSector1',
    ('VehicleScoringInfoV01', 136): 'mBestSector2',
    ('VehicleScoringInfoV01', 144): 'mBestLapTime',
    ('VehicleScoringInfoV01', 152): 'mLastSector1',
    ('VehicleScoringInfoV01', 160): 'mLastSector2',
    ('VehicleScoringInfoV01', 168): 'mLastLapTime',
    ('VehicleScoringInfoV01', 176): 'mCurSector1',
    ('VehicleScoringInfoV01', 184): 'mCurSector2',
    ('VehicleScoringInfoV01', 192): 'mNumPitstops',
    ('VehicleScoringInfoV01', 194): 'mNumPenalties',
    ('VehicleScoringInfoV01', 196): 'mIsPlayer',
    ('VehicleScoringInfoV01', 197): 'mControl',
    ('VehicleScoringInfoV01', 198): 'mInPits',
    ('VehicleScoringInfoV01', 199): 'mPlace',
    ('VehicleScoringInfoV01', 200): 'mVehicleClass',
    ('VehicleScoringInfoV01', 244): 'mTimeBehindLeader',
    ('VehicleScoringInfoV01', 264): 'mPos',
    ('VehicleScoringInfoV01', 272): 'mPos.y',
    ('VehicleScoringInfoV01', 280): 'mPos.z',
    ('VehicleScoringInfoV01', 288): 'mLocalVel',
    ('VehicleScoringInfoV01', 296): 'mLocalVel.y',
    ('VehicleScoringInfoV01', 304): 'mLocalVel.z',
    ('VehicleScoringInfoV01', 456): 'mHeadlights',
    ('VehicleScoringInfoV01', 457): 'mPitState',
    ('VehicleScoringInfoV01', 464): 'mTimeIntoLap',
    ('VehicleScoringInfoV01', 472): 'mEstimatedLapTime',
    ('VehicleScoringInfoV01', 504): 'mFlag',
    ('VehicleScoringInfoV01', 505): 'mUnderYellow',
    ('VehicleScoringInfoV01', 506): 'mCountLapFlag',
    ('VehicleScoringInfoV01', 507): 'mInGarageStall',
    ('VehicleScoringInfoV01', 524): 'mPitLapDist',
    ('VehicleScoringInfoV01', 578): 'mFuelFraction',
}


def layout(folder):
    clang = shutil.which('clang++') or shutil.which('clang')
    if not clang:
        sys.exit('clang introuvable')
    work = tempfile.mkdtemp(prefix='lmu-offsets-')
    for name in ('InternalsPlugin.hpp', 'PluginObjects.hpp'):
        shutil.copy(os.path.join(folder, name), work)
    for name, text in STUBS.items():
        open(os.path.join(work, name), 'w').write(text)
    smi = open(os.path.join(folder, 'SharedMemoryInterface.hpp'), encoding='utf-8', errors='replace').read()
    # Only the data structures: the classes around them call Windows functions that are not needed for a layout.
    a, b = smi.index('enum SharedMemoryEvent'), smi.index('class SharedMemoryLock')
    c, d = smi.index('struct SharedMemoryScoringData'), smi.index('static void CopySharedMemoryObj')
    open(os.path.join(work, 't.cpp'), 'w').write(
        '#include <stdint.h>\n#include <stddef.h>\n#include "InternalsPlugin.hpp"\n' + smi[a:b] + smi[c:d] +
        '\nSharedMemoryLayout L; ScoringInfoV01 a; VehicleScoringInfoV01 b; TelemInfoV01 c; TelemWheelV01 d;\n')
    out = subprocess.run([clang, '-target', 'x86_64-pc-windows-msvc', '-fms-extensions', '-fms-compatibility', '-std=c++17',
                          '-nostdinc', '-I', work, '-fsyntax-only', '-Xclang', '-fdump-record-layouts', 't.cpp'],
                         cwd=work, capture_output=True, text=True)
    shutil.rmtree(work, ignore_errors=True)
    if out.returncode != 0:
        sys.exit('compilation impossible :\n' + out.stderr[:2000])
    return out.stdout.split('*** Dumping AST Record Layout')


def fields(blocks, name):
    for blk in blocks:
        if re.search(r'^\s*0 \| struct ' + name + r'\s*$', blk, re.M):
            d = {}
            for m in re.finditer(r'^\s*(\d+) \|   (?! )(.+?) (\w+)\s*$', blk, re.M):
                d[int(m.group(1))] = (m.group(3), m.group(2))
            size = int(re.search(r'sizeof=(\d+)', blk).group(1))
            return d, size, blk
    sys.exit('structure absente : ' + name)


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    blocks = layout(sys.argv[1])
    S, s_size, _ = fields(blocks, 'ScoringInfoV01')
    V, v_size, _ = fields(blocks, 'VehicleScoringInfoV01')
    T, t_size, _ = fields(blocks, 'TelemInfoV01')
    W, w_size, _ = fields(blocks, 'TelemWheelV01')
    _, _, top = fields(blocks, 'SharedMemoryObjectOut')
    # Elements inside arrays and vectors that the plugin reads one by one.
    for base, count, step, table in ((128, 3, 8, W), (212, 3, 8, W), (110, 3, 1, S), (544, 8, 1, T)):
        for k in range(count):
            table.setdefault(base + k * step, (table[base][0] + '[%d]' % k, ''))
    for table in (S, V, T):
        for start, (name, kind) in list(table.items()):
            if kind == 'struct TelemVect3':
                for k, axis in enumerate('xyz'):
                    table.setdefault(start + 8 * k, (name + '.' + axis, 'double'))

    def at(path):
        m = re.search(r'^\s*(\d+) \|\s+.*\b' + path + r'\s*$', top, re.M)
        return int(m.group(1)) if m else None

    problems = []
    live = open(os.path.join(ROOT, 'src', 'Live.cs'), encoding='utf-8').read()
    const = {k: int(v) for k, v in re.findall(r'\b(Size|ScoringInfo|VehScoring|VehSize|TelemetryOff|TelemInfo|TelemSize|MaxVehicles) = (\d+)', live)}
    expected = {
        'ScoringInfo': at('scoringInfo'), 'VehScoring': at('vehScoringInfo'), 'VehSize': v_size,
        'TelemetryOff': at('telemetry'), 'TelemInfo': at('telemInfo'), 'TelemSize': t_size, 'MaxVehicles': 104,
    }
    expected['Size'] = expected['TelemInfo'] + 104 * t_size
    for key, value in expected.items():
        state = 'ok' if const.get(key) == value else 'DIFFÉRENT'
        if state != 'ok':
            problems.append(key)
        print('%-13s plugin %-7s officiel %-7s %s' % (key, const.get(key), value, state))
    if w_size != 260:
        problems.append('TelemWheelV01=%d' % w_size)

    pat = re.compile(r'(?:F64|F32|I32|I16|D|I|Text|BitConverter\.To\w+)\(\s*b\s*,\s*([A-Za-z.]+)\s*\+\s*(\d+)|b\[\s*([A-Za-z.]+)\s*\+\s*(\d+)\s*\]')
    tables = {'ScoringInfo': S, 'SI': S, 't': T, 'w': W, 'at': V, 'me': V, 'v': V, 'p': V, 'player': V, 'mine': V,
              'TelemetryOff': {0: ('activeVehicles', ''), 1: ('playerVehicleIdx', ''), 2: ('playerHasVehicle', '')}}
    seen = 0
    read = set()
    for f in sorted(glob.glob(os.path.join(ROOT, 'src', '**', '*.cs'), recursive=True)):
        for n, line in enumerate(open(f, encoding='utf-8'), 1):
            for m in pat.finditer(line):
                base = (m.group(1) or m.group(3)).split('.')[-1]
                offset = int(m.group(2) or m.group(4))
                table = tables.get(base)
                rel = os.path.relpath(f, ROOT)
                if table is None:
                    problems.append('%s:%d base inconnue %s' % (rel, n, base))
                    continue
                seen += 1
                if offset not in table:
                    problems.append('%s:%d %s + %d ne tombe sur aucun champ' % (rel, n, base, offset))
                    continue
                group = 'TelemInfoV01' if table is T else 'TelemWheelV01' if table is W else 'ScoringInfoV01' if table is S else 'VehicleScoringInfoV01' if table is V else 'SharedMemoryTelemetryData'
                name = table[offset][0]
                read.add((group, offset, name))
                if (group, offset) in NAMES and NAMES[(group, offset)] != name:
                    problems.append('%s:%d %s + %d est maintenant %s (vérifié le 06/12/2026 : %s)' % (rel, n, base, offset, name, NAMES[(group, offset)]))
    print('lectures contrôlées :', seen)
    if '--noms' in sys.argv:
        for g, o, name in sorted(read):
            print("    ('%s', %d): '%s'," % (g, o, name))
    for p in problems:
        print('PROBLÈME', p)
    print('OK' if not problems else 'ÉCARTS : %d' % len(problems))
    return 1 if problems else 0


if __name__ == '__main__':
    sys.exit(main())
