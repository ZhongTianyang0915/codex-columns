@echo off
setlocal
set "compiler=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%compiler%" (
    echo Windows .NET Framework x64 compiler not found. 1>&2
    exit /b 1
)
"%compiler%" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize+ /r:System.Windows.Forms.dll /win32icon:"%~dp0MatrixColumns.ico" /out:"%~dp0CodexColumns.exe" "%~dp0ColumnEntry.cs"
exit /b %errorlevel%
