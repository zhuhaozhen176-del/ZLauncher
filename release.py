from pathlib import Path
from zipfile import ZipFile,ZIP_DEFLATED
base=Path('payload')
paths=[p for p in base.rglob('*') if p.is_file() and (p.name in {'Agreement.zh-CN.txt','Agreement.en.txt','MPL-2.0.txt','WebView2-LICENSE.txt','WebView2-NOTICE.txt','ZLauncher-NOTICES.txt','ZAccountBootstrap.java','ZAccountBootstrap.jar','ms_account.py','Z启动器.exe','ui.html','ZLauncher.png','ZLauncher.ico','Start-Launcher.bat','README-先读我.md','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll'} or (p.parent==base and p.suffix in {'.cs','.py'}) or p.relative_to(base).parts[0]=='python') and '__pycache__' not in p.parts]
for target,prefix in [('ZLauncherPayload.zip',''),('ZLauncher-AccountPreview-1.7.1.zip','ZLauncher-AccountPreview-1.7.1/')]:
    with ZipFile(target,'w',compression=ZIP_DEFLATED) as archive:
        for p in paths: archive.write(p,prefix+p.relative_to(base).as_posix())
    with ZipFile(target) as archive:
        assert not archive.testzip()
        assert all(prefix+n in archive.namelist() for n in ('Agreement.zh-CN.txt','Agreement.en.txt','MPL-2.0.txt','ZLauncher-NOTICES.txt','WebView2-LICENSE.txt','WebView2-NOTICE.txt','Lan.cs','lan.py','launcher.py','python/python.exe','ZAccountBootstrap.java','ZAccountBootstrap.jar','ms_account.py','Z启动器.exe'))
        print('ZIP verified',len(paths))

