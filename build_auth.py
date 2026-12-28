import subprocess
import tempfile
import zipfile

with tempfile.TemporaryDirectory() as tmp:
    subprocess.run(["javac", "--release", "8", "-d", tmp, "ZAccountBootstrap.java"], check=True)
    with zipfile.ZipFile("ZAccountBootstrap.jar","w") as jar:
        jar.write(tmp+"/ZAccountBootstrap.class","ZAccountBootstrap.class")
