@echo off
rem Runs the patched CD version of Quarantine in DOSBox Staging.
rem   C: = parent of %QUARANTINE_DOS_DIR% (game lives in C:\Q, as the installer set it up)
rem   D: = the CD image (%QUARANTINE_CD_DIR%\quarantine.cue, with CD music)
rem Optional first argument: Q (default), QVIDAUD (with intro video) or QVIDEO.
setlocal
if "%QUARANTINE_DOS_DIR%"=="" (echo QUARANTINE_DOS_DIR is not set. See docs\SETUP.md & exit /b 1)
if "%QUARANTINE_CD_DIR%"=="" (echo QUARANTINE_CD_DIR is not set. See docs\SETUP.md & exit /b 1)
if not exist "%QUARANTINE_DOS_DIR%\SKIPIT.EXE" (echo SKIPIT.EXE not found in %QUARANTINE_DOS_DIR% & exit /b 1)
if not exist "%QUARANTINE_CD_DIR%\quarantine.cue" (echo quarantine.cue not found in %QUARANTINE_CD_DIR% & exit /b 1)
set DOSBOX=%LOCALAPPDATA%\Programs\DOSBox Staging\dosbox.exe
if not exist "%DOSBOX%" (echo DOSBox Staging not found. Run tools\fetch_tools.ps1 & exit /b 1)
set LAUNCH=%1
if "%LAUNCH%"=="" set LAUNCH=Q
rem Screenshots (Ctrl+F5 in DOSBox Staging) go to docs\screenshots\reference (gitignored: game art).
set CAPTURE=%~dp0..\docs\screenshots\reference
if not exist "%CAPTURE%" mkdir "%CAPTURE%"
rem cycles: the game needs a fast 486; 60000 keeps it smooth without max-cycles stutter
"%DOSBOX%" --noprimaryconf --nolocalconf ^
  -set "cpu cycles=60000" -set "dosbox memsize=16" -set "sblaster sbtype=sb16" ^
  -set "capture capture_dir=%CAPTURE%" -set "capture default_image_capture_formats=raw upscaled" ^
  -c "mount c %QUARANTINE_DOS_DIR%\.." ^
  -c "imgmount d %QUARANTINE_CD_DIR%\quarantine.cue -t iso" ^
  -c "c:" -c "cd \Q" -c "%LAUNCH%" -c "exit"
