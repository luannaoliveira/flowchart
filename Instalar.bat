@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
title Instalando o Flowchart
echo.
echo  ==========================================
echo    Flowchart - instalacao
echo  ==========================================
echo.

rem 1) Tira a marca de "baixado da internet" dos arquivos do pacote
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -LiteralPath '%~dp0' -Recurse | Unblock-File" >nul 2>nul

rem 2) Compilador C# que ja vem no Windows (.NET Framework 4.8)
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo  [ERRO] Nao encontrei o compilador do .NET Framework 4 neste Windows.
  echo         Ele vem com o Windows 10/11. Fale com o suporte para habilitar o .NET Framework 4.8.
  goto :fim_erro
)

rem 3) Compila numa pasta temporaria
set "TMPDIR=%TEMP%\flowchart-build"
if exist "%TMPDIR%" rmdir /s /q "%TMPDIR%"
mkdir "%TMPDIR%"

rem Icone do exe, dos atalhos e da janela: codigo\recursos\icone.ico (logo do Flowchart).
set "ICONE=codigo\recursos\icone.ico"
echo  Compilando...
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%TMPDIR%\Flowchart.exe" /win32icon:"%ICONE%" ^
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Xml.Linq.dll /r:System.Web.Extensions.dll ^
  /r:System.Drawing.dll /r:System.Xml.dll /r:System.Windows.Forms.dll ^
  /resource:codigo\recursos\regras.json,OsmFluxos.regras.json /resource:codigo\recursos\pagina.html,OsmFluxos.pagina.html ^
  /resource:"%ICONE%",OsmFluxos.icone.ico /resource:codigo\recursos\marca.png,OsmFluxos.marca.png codigo\src\*.cs
if errorlevel 1 (
  echo.
  echo  [ERRO] A compilacao falhou. Mande um print desta janela para quem te passou o pacote.
  goto :fim_erro
)

rem 4) Instala na pasta do usuario (nao precisa de administrador)
set "DEST=%LOCALAPPDATA%\Programs\Flowchart"
if not exist "%DEST%" mkdir "%DEST%"
copy /y "%TMPDIR%\Flowchart.exe" "%DEST%\" >nul
if errorlevel 1 (
  echo  [ERRO] Nao consegui copiar para "%DEST%". Feche o Flowchart se ele estiver aberto e rode de novo.
  goto :fim_erro
)
rem regras.json: preserva ajustes locais; a versao nova fica ao lado como regras.padrao.json
if exist "%DEST%\regras.json" (
  copy /y "codigo\recursos\regras.json" "%DEST%\regras.padrao.json" >nul
) else (
  copy /y "codigo\recursos\regras.json" "%DEST%\regras.json" >nul
)
copy /y "%ICONE%" "%DEST%\icone.ico" >nul
copy /y "LEIA-ME.md" "%DEST%\" >nul
copy /y "Desinstalar.bat" "%DEST%\" >nul
if exist "%DEST%\*.par" del /q "%DEST%\*.par" >nul 2>nul

rmdir /s /q "%TMPDIR%" >nul 2>nul

rem 5) Atalhos na area de trabalho e no menu Iniciar
set "ALVO=%DEST%\Flowchart.exe"
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$w=New-Object -ComObject WScript.Shell; foreach($p in @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))){ $s=$w.CreateShortcut((Join-Path $p 'Flowchart.lnk')); $s.TargetPath=$env:ALVO; $s.WorkingDirectory=$env:DEST; $s.IconLocation=$env:ALVO; $s.Description='Fluxogramas do COM a partir dos cartridges .par'; $s.Save() }"

echo.
echo  Pronto! O Flowchart foi instalado em:
echo    %DEST%
echo  Atalhos criados na area de trabalho e no menu Iniciar.
echo.
choice /c SN /n /m "  Abrir o Flowchart agora? (S/N) "
if errorlevel 2 goto :fim
start "" "%ALVO%"
goto :fim

:fim_erro
echo.
pause
exit /b 1

:fim
endlocal
exit /b 0
