$ErrorActionPreference='Stop'
$compiler='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$src=Get-ChildItem -File -Filter '*.cs' | Where-Object {$_.Name -notmatch 'Tests|Installer\.cs$|IconGenerator' -or $_.Name -eq 'GamePackageInstaller.cs'} | Select-Object -ExpandProperty Name
$refs=@('/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/r:Microsoft.VisualBasic.dll')
New-Item -ItemType Directory -Force payload | Out-Null
$refs += @('/r:Microsoft.Web.WebView2.Core.dll','/r:Microsoft.Web.WebView2.WinForms.dll')
& $compiler /platform:x64 /nologo /nowarn:0649,1998 /target:winexe /win32icon:ZLauncher.ico '/out:payload\Z启动器.exe' $refs $src
if($LASTEXITCODE){throw 'compile failed'}
Copy-Item -Path $src -Destination payload -Force
Copy-Item -LiteralPath LICENSE -Destination payload/MPL-2.0.txt -Force
Copy-Item -Path Agreement.zh-CN.txt,Agreement.en.txt,WebView2-LICENSE.txt,WebView2-NOTICE.txt,ZLauncher-NOTICES.txt -Destination payload -Force
python build_auth.py
if($LASTEXITCODE){throw 'Java bootstrap build failed'}
Copy-Item -Path updater.py,ms_account.py,ZAccountBootstrap.java,ZAccountBootstrap.jar,launcher.py,world_saves.py,lan.py,install_*.py,instance_maintenance.py,java_runtime.py,mod_manager.py,reliable_download.py,README-先读我.md,ui.html,Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.WinForms.dll,WebView2Loader.dll,ZLauncher.ico,ZLauncher.png,Start-Launcher.bat -Destination payload -Force


