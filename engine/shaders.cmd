@echo off
rem Where the shader cache goes, asked again. Close the game first.
rem
rem   shaders.cmd              keep an existing cache (shown with what it holds) or start a new one
rem   shaders.cmd D:\ZarpCache  use that folder (its own cache if it holds one, else a new cache in it)
setlocal
if "%~1"=="" (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bin\launch.ps1" -ChooseCache
) else (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bin\launch.ps1" -ChooseCache -ChooseCacheDir "%~1"
)
pause
