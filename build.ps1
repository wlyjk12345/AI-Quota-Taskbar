$ErrorActionPreference = 'Stop'
$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows .NET Framework C# compiler was not found.' }

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    "/win32icon:$projectDir\assets\app.ico",
    "/win32manifest:$projectDir\app.manifest",
    "/out:$projectDir\AI-Quota-Taskbar.exe",
    '/r:System.Windows.Forms.dll',
    '/r:System.Drawing.dll',
    '/r:System.Web.Extensions.dll',
    "$projectDir\src\AssemblyInfo.cs",
    "$projectDir\src\Program.cs",
    "$projectDir\src\Quota.cs"
)

& $compiler @argsList
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Output "Built $projectDir\AI-Quota-Taskbar.exe"
