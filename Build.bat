@echo off
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Could not find the C# compiler that comes with the .NET Framework.
  pause
  exit /b 1
)
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:app.ico /resource:art\day0.png,day0.png /resource:art\day1.png,day1.png /resource:art\eve0.png,eve0.png /resource:art\eve1.png,eve1.png /resource:art\back.png,back.png /resource:art\front.png,front.png /resource:art\santa.png,santa.png /resource:art\mask.png,mask.png /resource:art\xmas.png,xmas.png /out:ChristmasFireside.exe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll Program.cs Scene.cs Audio.cs Songs.cs
if errorlevel 1 (
  echo.
  echo BUILD FAILED. Copy the messages above and send them to Claude.
  echo If Christmas Fireside is open, close it and try again.
) else (
  echo.
  echo Success. Double-click ChristmasFireside.exe to start.
)
pause
