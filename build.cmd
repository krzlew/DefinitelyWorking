@echo off
REM Build DefinitelyWorking.exe natively on Windows using the compiler that ships with
REM .NET Framework 4.x. No SDK or NuGet required.

setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "%CSC%" (
    echo error: C# compiler not found at %CSC%
    exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    /out:"%~dp0DefinitelyWorking.exe" "%~dp0DefinitelyWorking.cs"

if errorlevel 1 exit /b 1
echo built: %~dp0DefinitelyWorking.exe
