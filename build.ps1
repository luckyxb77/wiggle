$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $compiler)) { throw 'Install .NET Framework 4.8 on 64-bit Windows.' }
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$app = Join-Path $out 'Wiggle.exe'
$sources = (Get-ChildItem "$PSScriptRoot\src\*.cs").FullName
& $compiler /nologo /target:winexe /optimize+ /codepage:65001 /r:Microsoft.CSharp.dll "/win32icon:$PSScriptRoot\assets\Wiggle.ico" "/out:$app" $sources
if ($LASTEXITCODE) { throw 'Compilation failed.' }
$test = Start-Process -FilePath $app -ArgumentList '--self-test' -Wait -PassThru -WindowStyle Hidden
if ($test.ExitCode -ne 0) { throw "Gesture test failed with code $($test.ExitCode)." }
Write-Host "All gesture tests passed. Built $app"
