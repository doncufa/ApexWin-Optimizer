@echo off
setlocal
cd /d "%~dp0"
title Compilando ApexWin.exe...

if not exist "ApexWin.cs" (
    echo [ERROR] No se encontro ApexWin.cs en esta carpeta.
    pause
    exit /b 1
)

echo Compilando ApexWin.exe mediante PowerShell nativo...

powershell -NoProfile -ExecutionPolicy Bypass -Command "$code = [IO.File]::ReadAllText('ApexWin.cs', [Text.Encoding]::UTF8); $cp = New-Object System.CodeDom.Compiler.CompilerParameters; $cp.GenerateExecutable = $true; $cp.OutputAssembly = 'ApexWin.exe'; $opts = '/target:winexe /platform:anycpu /optimize+'; if (Test-Path 'ApexWin.manifest') { $opts += ' /win32manifest:ApexWin.manifest' }; $cp.CompilerOptions = $opts; $cp.ReferencedAssemblies.AddRange(@('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Management.dll','Microsoft.CSharp.dll')); $res = (New-Object Microsoft.CSharp.CSharpCodeProvider).CompileAssemblyFromSource($cp, $code); if ($res.Errors.HasErrors) { foreach ($e in $res.Errors) { Write-Host $e.ToString() -ForegroundColor Red }; exit 1 } else { exit 0 }"

if %ERRORLEVEL% EQU 0 (
    echo.
    echo [OK] ApexWin.exe generado con exito!
) else (
    echo.
    echo [ERROR] Fallo la compilacion. Revisa los mensajes en rojo arriba.
)
echo.
pause