"""Run only against a disposable central database with two fresh bootstrap businesses.
Set XPOS_API_URL (default http://localhost:5080), XPOS_TEST_A and XPOS_TEST_B to JSON
login objects (businessId, branchId, deviceId, username, password).
Writes test products/customer/user and disables the test user. Never use on live data.
"""
import json, os, uuid, urllib.request, urllib.error
base=os.getenv('XPOS_API_URL','http://localhost:5080').rstrip('/')
a=json.loads(os.environ['XPOS_TEST_A']); b=json.loads(os.environ['XPOS_TEST_B'])
assert a['businessId'] != b['businessId'], 'Two different businesses are required'
def req(method,path,data=None,token=None,expected=200):
    headers={'Content-Type':'application/json'}
    if token: headers['Authorization']='Bearer '+token
    request=urllib.request.Request(base+path, None if data is None else json.dumps(data).encode(),headers,method=method)
    try:
        with urllib.request.urlopen(request,timeout=20) as response:
            code=response.status; raw=response.read()
    except urllib.error.HTTPError as err:
        code=err.code;raw=err.read()
    assert code==expected,(method,path,code,expected)
    return json.loads(raw) if raw else None
p='/api/v1'
req('GET','/health/ready')
req('GET',p+'/products',expected=401)
ta=req('POST',p+'/auth/login',a)['accessToken'];tb=req('POST',p+'/auth/login',b)['accessToken']
assert req('GET',p+'/auth/me',token=ta)['businessId']==a['businessId']
req('POST',p+'/auth/login',dict(a,deviceId=b['deviceId']),expected=401)
pid=str(uuid.uuid4());sku='test-'+pid[:12]
product=dict(id=pid,name='Smoke test product',barcode='',sku=sku,category='Test',unit='pcs',cost=100,price=150,active=True,trackInventory=True,minimumStock=5,revision=0)
created=req('POST',p+'/products',product,ta,201);assert created['revision']==1
req('POST',p+'/products',dict(product,id=str(uuid.uuid4())),ta,409)
req('GET',p+'/products/'+pid,token=tb,expected=404)
req('PUT',p+'/products/'+pid,dict(product,revision=1),tb,409)
assert req('PUT',p+'/products/'+pid,dict(product,revision=1,price=160),ta)['revision']==2
req('PUT',p+'/products/'+pid,dict(product,revision=1),ta,409)
req('GET',p+'/products?limit=201',token=ta,expected=400)
cid=str(uuid.uuid4());customer=dict(id=cid,name='Smoke test customer',phone='',email='',address='',notes='',groups=['VIP'],allowMessages=False,active=True,revision=0)
req('POST',p+'/customers',customer,ta,201);req('GET',p+'/customers/'+cid,token=tb,expected=404)
uid=str(uuid.uuid4());username='cashier-'+uid[:12];password='Test-'+str(uuid.uuid4())
req('POST',p+'/users',dict(id=uid,username=username,password=password,role='Cashier'),ta,201)
tc=req('POST',p+'/auth/login',dict(a,username=username,password=password))['accessToken']
req('GET',p+'/products',token=tc,expected=403);req('POST',p+'/products',product,tc,403)
req('POST',p+'/users/'+uid+'/disable',token=ta,expected=204);req('GET',p+'/auth/me',token=tc,expected=401)
if req('GET',p+'/auth/me',token=ta)['plan']=='Advanced':
    branch=str(uuid.uuid4());device=str(uuid.uuid4())
    req('POST',p+'/branches',dict(id=branch,name='Smoke test branch'),ta,201)
    req('POST',p+'/branches/'+branch+'/devices',dict(id=device,name='Test counter'),ta,201)
    td=req('POST',p+'/auth/login',dict(a,branchId=branch,deviceId=device))['accessToken']
    req('GET',p+'/products/'+pid,token=td,expected=404)
    req('GET',p+'/customers/'+cid,token=td,expected=404)
    req('POST',p+'/auth/logout',token=td,expected=204)
req('POST',p+'/auth/logout',token=ta,expected=204);req('GET',p+'/auth/me',token=ta,expected=401)
req('POST',p+'/auth/logout',token=tb,expected=204)
print('Central API smoke checks passed.')
