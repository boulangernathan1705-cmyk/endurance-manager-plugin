@echo off
rem Benchmark d'Endurance Manager : choisir le scénario, le reste est automatique (voir Benchmark.ps1).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Benchmark.ps1"
