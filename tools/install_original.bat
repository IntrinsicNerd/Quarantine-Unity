@echo off
rem Runs the original Quarantine CD installer in DOSBox Staging.
rem   C: = %QUARANTINE_WORK%\install   (the game installs to C:\Q)
rem   D: = the CD (cue/bin made from the .nrg, see docs\DATA_SOURCES.md)
rem Answer: any key, C:\Q, y, 2 (complete install), y, n
setlocal
if "%QUARANTINE_WORK%"=="" set QUARANTINE_WORK=C:\Games\Quarantine_work
set DOSBOX=%LOCALAPPDATA%\Programs\DOSBox Staging\dosbox.exe
if not exist "%DOSBOX%" (echo DOSBox Staging not found. Run tools\fetch_tools.ps1 & exit /b 1)
if not exist "%QUARANTINE_WORK%\cdimage\quarantine.cue" (echo Missing %QUARANTINE_WORK%\cdimage\quarantine.cue & exit /b 1)
if not exist "%QUARANTINE_WORK%\install" mkdir "%QUARANTINE_WORK%\install"
"%DOSBOX%" --noprimaryconf --nolocalconf -set "cpu cycles=max" ^
  -c "mount c %QUARANTINE_WORK%\install" ^
  -c "imgmount d %QUARANTINE_WORK%\cdimage\quarantine.cue -t iso" ^
  -c "d:" -c "install.exe" -c "exit"
