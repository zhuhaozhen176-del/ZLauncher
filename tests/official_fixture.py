import sys, json, zipfile, time
from pathlib import Path
assert sys.argv[1:3]==['download','1.20.1']
root=Path(sys.argv[3])
root.mkdir(exist_ok=True)
dest=root/'sample-1.20.1.zip'
print('PROGRESS\tTesting 1/2',flush=True)
time.sleep(.4)
with zipfile.ZipFile(dest,'w') as z:
 for f in ['versions/1.20.1/1.20.1.jar','versions/1.20.1/1.20.1.json','libraries/a.jar','assets/indexes/1.json','assets/objects/aa/'+'a'*40]:
  z.writestr('.minecraft/'+f,'{"id":"1.20.1"}')
print('RESULT\t'+json.dumps({'version':'1.20.1','path':str(dest)}))
