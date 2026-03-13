@echo off
setlocal

set "ROOT=%~dp0"
set "SRC=%ROOT%src\Program.cs"
set "DIST=%ROOT%dist"
set "FRAMEWORK_DIR=C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FRAMEWORK_DIR%\csc.exe"

if not exist "%CSC%" (
    set "FRAMEWORK_DIR=C:\Windows\Microsoft.NET\Framework\v4.0.30319"
    set "CSC=%FRAMEWORK_DIR%\csc.exe"
)

if not exist "%CSC%" (
    echo csc.exe not found
    exit /b 1
)

if not exist "%DIST%" mkdir "%DIST%"

"%CSC%" /nologo /noconfig /target:winexe /optimize+ /out:"%DIST%\SedentaryReminder.exe" /r:%FRAMEWORK_DIR%\mscorlib.dll /r:%FRAMEWORK_DIR%\System.dll /r:%FRAMEWORK_DIR%\System.Windows.Forms.dll /r:%FRAMEWORK_DIR%\System.Drawing.dll "%SRC%"

if errorlevel 1 exit /b 1

echo Build complete: %DIST%\SedentaryReminder.exe
