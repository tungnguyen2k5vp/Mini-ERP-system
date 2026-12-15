"""Retained isolated MiniErp SQL/API lifecycle check; never uses a user DB."""
import base64,hashlib,http.client,json,os,socket,subprocess,sys,time
from pathlib import Path
from uuid import uuid4
sys.path.insert(0,'D:/ReactJS/TungOS')
from windows_process import OwnedProcess
from local_security import harden_data_root
source=Path(__file__).resolve().parents[1]
build=Path(os.environ['MINIERP_TUNGOS_BUILD'])
artifact=source/'.work'/('tungos-test-'+uuid4().hex);artifact.mkdir()
runtime=artifact/'runtime';runtime.mkdir();harden_data_root(runtime,artifact,backup_parent=artifact)
database='MiniErp_Test_TungOS_'+uuid4().hex
with socket.socket() as sock:sock.bind(('127.0.0.1',0));port=sock.getsockname()[1]
origin='https://127.0.0.1:'+str(port)
password=base64.b64encode(os.urandom(24)).decode()+'Aa9!'
env={**os.environ,'TUNGOS_TEST_MODE':'1','TUNGOS_TEST_ROOT':str(runtime),'ConnectionStrings__Erp':f'Server=lpc:localhost;Database={database};Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=5','ASPNETCORE_ENVIRONMENT':'Testing','Auth__SigningKey':base64.b64encode(os.urandom(48)).decode(),'Auth__PublicOrigin':origin,'Seed__AdminEmail':'synthetic@minierp.example','Seed__AdminPassword':password,'DOTNET_GENERATE_ASPNET_CERTIFICATE':'false'}
command=['dotnet',str(build/'MiniErp.Api.dll'),'--urls','http://127.0.0.1:'+str(port)]
def oneshot(name,args,extra=None):
 with (artifact/(name+'.log')).open('wb') as log:return subprocess.run(command+args,cwd=build,env={**env,**(extra or {})},stdout=log,stderr=subprocess.STDOUT,timeout=120).returncode
def sql(query):
 result=subprocess.run(['sqlcmd','-S','lpc:localhost','-E','-C','-l','5','-b','-h','-1','-W','-Q','SET NOCOUNT ON; '+query],capture_output=True,text=True,timeout=30)
 assert result.returncode==0,result.stdout+result.stderr
 return result.stdout.strip()
def fingerprint():return sql(f'USE [{database}]; SELECT COUNT(*) FROM __EFMigrationsHistory; SELECT COUNT(*) FROM auth.Users; SELECT SUM(rows) FROM sys.partitions WHERE index_id IN(0,1);')
assert oneshot('initialize',['--tungos-initialize'])==0
before=fingerprint()
other=artifact/'refusal-runtime';other.mkdir()
assert oneshot('existing-refusal',['--tungos-initialize'],{'TUNGOS_TEST_ROOT':str(other)})!=0
assert 'Existing database initialization refused' in (artifact/'existing-refusal.log').read_text()
assert fingerprint()==before
assert oneshot('seed-refusal',['--seed'])!=0
assert fingerprint()==before
assert oneshot('user-name-refusal',[],{'ConnectionStrings__Erp':'Server=lpc:localhost;Database=MiniErp;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'})!=0
assert (runtime/'database-owner.txt').read_text()==database
process=None
try:
 log=(artifact/'server.log').open('wb')
 process=OwnedProcess(command,cwd=build,env=env,stdout=log,stderr=subprocess.STDOUT,stdin=subprocess.DEVNULL,shell=False,creationflags=subprocess.CREATE_NEW_PROCESS_GROUP)
 def request(method,path,body=None,token=None):
  conn=http.client.HTTPConnection('127.0.0.1',port,timeout=5)
  headers={'Origin':origin,'Content-Type':'application/json','X-MiniErp-Session':'1'}
  if token:headers['Authorization']='Bearer '+token
  conn.request(method,path,json.dumps(body) if body else None,headers);response=conn.getresponse();raw=response.read();status=response.status;conn.close();return status,raw
 for _ in range(160):
  assert process.poll() is None,'API exited'
  try:
   if request('GET','/health/ready')[0]==200:break
  except OSError:pass
  time.sleep(.25)
 else:raise AssertionError('SQL readiness timeout')
 assert request('GET','/health/live')[0]==200
 assert request('GET','/api/v1/products/')[0]==401
 status,raw=request('POST','/api/v1/auth/login',{'email':'synthetic@minierp.example','password':password});assert status==200,(status,raw)
 token=json.loads(raw)['accessToken']
 assert request('GET','/api/v1/auth/me',token=token)[0]==200
 status,raw=request('GET','/api/v1/products/',token=token);assert status==200,(status,raw)
 assert list((runtime/'keys').glob('key-*.xml'))
 assert all('encryptedSecret' in p.read_text(encoding='utf-8-sig') for p in (runtime/'keys').glob('key-*.xml'))
finally:
 if process:
  if process.poll() is None:process.kill();process.wait(timeout=10)
  process.close()
  log.close()
try:
 with socket.create_connection(('127.0.0.1',port),timeout=.5):raise AssertionError('Owned API still listening')
except OSError:pass
report={'status':'PASSED','database':database,'runtime':str(runtime),'build':str(build),'dll_sha256':hashlib.sha256((build/'MiniErp.Api.dll').read_bytes()).hexdigest(),'checks':['fresh isolated DB initialization','existing DB initialization refused with unchanged counts','ordinary seed refused','user database name refused','actual SQL readiness','anonymous catalog401','synthetic login/me/catalog200','isolated Windows DPAPI keys','owned process stopped port closed'],'before_existing_refusal':before}
(artifact/'result.json').write_text(json.dumps(report,indent=2),encoding='utf-8');print('PASS',artifact)


