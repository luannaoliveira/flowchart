@echo off
chcp 65001 >nul
title Desinstalando o Flowchart
set "DEST=%LOCALAPPDATA%\Programs\Flowchart"
choice /c SN /n /m "Remover o Flowchart deste computador? (S/N) "
if errorlevel 2 exit /b 0
taskkill /im "Flowchart.exe" /f >nul 2>nul
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "foreach($p in @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))){ Remove-Item -LiteralPath (Join-Path $p 'Flowchart.lnk') -ErrorAction SilentlyContinue }"
if exist "%APPDATA%\Flowchart" rmdir /s /q "%APPDATA%\Flowchart"
rem a pasta do app sai por ultimo (este .bat pode estar dentro dela)
start "" /b cmd /c "timeout /t 1 >nul & rmdir /s /q ""%DEST%"""
echo Flowchart removido. Os fluxogramas que voce gerou continuam onde foram salvos.
timeout /t 3 >nul
