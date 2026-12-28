. ./build.ps1
python release.py
if($LASTEXITCODE){throw 'ZIP error'}
& $compiler /nologo /target:exe /out:InstallerTests.exe /main:ZLauncherSetup.InstallerTests /resource:ZLauncherPayload.zip,ZLauncherPayload $refs Installer.cs InstallerTests.cs
if($LASTEXITCODE){throw 'installer tests build error'}
.\InstallerTests.exe
if($LASTEXITCODE){throw 'installer test error'}
& $compiler /nologo /target:winexe /win32icon:ZLauncher.ico '/out:./ZLauncher-1.7.0-Windows-Microsoft-Preview.exe' /resource:ZLauncherPayload.zip,ZLauncherPayload $refs Installer.cs
if($LASTEXITCODE){throw 'installer build error'}
Get-ChildItem '.' -Filter '*1.7.0*' | Select-Object Name,Length

