# Run from the repository root after a Windows build, with embedded Python in payload.
$ErrorActionPreference="Stop"
. ./build.ps1
$test=New-Item -ItemType Directory (Join-Path $env:TEMP ("ZDownloadTest-"+[guid]::NewGuid()))
Copy-Item payload\*.dll,payload\ui.html,payload\*.py -Destination $test
Copy-Item payload\python -Destination $test -Recurse
Copy-Item tests\official_fixture.py -Destination (Join-Path $test "install_official.py") -Force
New-Item -ItemType File (Join-Path $test "download-test-only")|Out-Null
& $compiler /nologo /nowarn:0649,1998 /platform:x64 /target:exe /main:QidongqiPortable.MainForm "/out:$test\TestDownload.exe" $refs $src tests\DownloadFlowTests.cs
if ($LASTEXITCODE) { throw "Test build failed" }
Push-Location $test
try {
    .\TestDownload.exe
    if ($LASTEXITCODE) { throw "Download flow failed" }
} finally { Pop-Location }
