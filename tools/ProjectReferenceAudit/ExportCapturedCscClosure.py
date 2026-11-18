import argparse,hashlib,json,pathlib,re,sys,textwrap
p=argparse.ArgumentParser();p.add_argument('--log',default=r'C:\Users\Yuriy\AppData\Local\Temp\processor-ise-csc-generator-7090497d51914ec6bd2ff9cf1e87452d\build.diag.log');p.add_argument('--output',default=r'artifacts/processor-20261114/csc-project-closure-v7/closure.json');p.add_argument('--self-test-raw-task-parameters',action='store_true');a=p.parse_args()
logpath=pathlib.Path(a.log);raw=logpath.read_bytes();text=raw.decode('utf-8',errors='replace')
projects=set(re.findall(r'MSBuildProjectFullPath = (.+?\.csproj)',text));byname={pathlib.Path(x).stem:x for x in projects}
starts=list(re.finditer(r'Задача "Csc" \(Идентификатор задачи TaskId:(\d+)\)',text))
if not starts: raise SystemExit('No Csc tasks found')
def items(block,name):
 m=re.search(r'Параметр задачи:\s*\n\s+'+re.escape(name)+r'=\s*\n(.*?)(?=\s+Параметр задачи:|\s+Setting |\s+Переменные среды|Выполнение задачи|$)',block,re.S)
 if not m:
  # MSBuild's diagnostic logger puts short, single-item parameters on the
  # same line as "Параметр задачи:". The old multiline-only parser silently
  # dropped these inputs (notably a singleton EmbeddedFiles entry).
  m=re.search(r'Параметр задачи:'+re.escape(name)+r'=([^\r\n]*)',block)
  if not m:return []
  result=[]
  value=re.sub(r'\s*\(Идентификатор задачи TaskId:\d+\)$','',m.group(1).strip())
  if value.lower().endswith(('.cs','.dll','.exe','.globalconfig','.editorconfig')) and not re.match(r'^[A-Za-z][A-Za-z0-9]*=',value):result.append(value)
  return result
 result=[]
 for line in m.group(1).splitlines():
  value=re.sub(r'\s*\(Идентификатор задачи TaskId:\d+\)$','',line.strip())
  if value.lower().endswith(('.cs','.dll','.exe','.globalconfig','.editorconfig')) and not re.match(r'^[A-Za-z][A-Za-z0-9]*=',value):result.append(value)
 return result
def prop(block,name):
 m=re.search(r'Параметр задачи:'+re.escape(name)+r'=([^\r\n]*)(?:\r?\n|$)',block)
 return re.sub(r'\s*\(Идентификатор задачи TaskId:\d+\)$','',m.group(1)).strip() if m else None
def raw_task_parameters(block):
 # Keep the original parameter order and every occurrence. Scalar values stay
 # scalar; list/object parameters retain their nested text after line-ending,
 # common-indent, and MSBuild TaskId decoration normalization only.
 headers=list(re.finditer(r'(?m)^[ \t]*Параметр задачи:(.*?)(?=\r?$)',block))
 result=[]
 for i,match in enumerate(headers):
  end=headers[i+1].start() if i+1<len(headers) else len(block)
  tail=block[match.end():end]
  inline=match.group(1).strip()
  if inline:
   name,sep,value=inline.partition('=')
   if not sep: continue
   value=re.sub(r'\s*\(Идентификатор задачи TaskId:\d+\)$','',value).rstrip()
   result.append({'name':name.strip(),'form':'scalar','value':value})
   continue
  lines=tail.splitlines()
  first=next((j for j,line in enumerate(lines) if line.strip()),None)
  if first is None: continue
  parameter=re.match(r'^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$',lines[first])
  if not parameter: continue
  name,value=parameter.group(1),parameter.group(2)
  remaining=lines[first+1:]
  if value:
   # A nonempty first line is an inline scalar; diagnostic logs place its
   # TaskId marker on the same line.
   value=re.sub(r'\s*\(Идентификатор задачи TaskId:\d+\)$','',value).rstrip()
   result.append({'name':name,'form':'scalar','value':value})
  else:
   normalized='\n'.join(remaining).replace('\r','')
   normalized='\n'.join(re.sub(r'\s*\(Идентификатор задачи TaskId:\d+\)$','',line).rstrip() for line in normalized.split('\n'))
   normalized=textwrap.dedent(normalized).strip('\n')
   result.append({'name':name,'form':'block','value':normalized})
 return result
if a.self_test_raw_task_parameters:
 fixture='''Задача "Csc" (Идентификатор задачи TaskId:7)\n  Параметр задачи:Deterministic=True (Идентификатор задачи TaskId:7)\n  Параметр задачи:\n      Sources=\n          C:\\src\\A.cs\n              Link=A.cs\n          C:\\src\\B.cs (Идентификатор задачи TaskId:7)\n  Параметр задачи:TargetType=Library (Идентификатор задачи TaskId:7)\n Выполнение задачи "Csc" завершено.'''
 parsed=raw_task_parameters(fixture)
 expected=[{'name':'Deterministic','form':'scalar','value':'True'},{'name':'Sources','form':'block','value':'C:\\src\\A.cs\n    Link=A.cs\nC:\\src\\B.cs'},{'name':'TargetType','form':'scalar','value':'Library'}]
 if parsed!=expected: raise SystemExit('raw Csc task parameter parser fixture failed: '+repr(parsed))
 print(json.dumps({'status':'PASS_RAW_CSC_TASK_PARAMETER_FIXTURE','parameters':parsed},indent=2));sys.exit(0)
def identity(path):
 q=pathlib.Path(path)
 if not q.is_absolute(): raise ValueError(f'Expected resolved absolute input, got {path}')
 if not q.is_file(): raise FileNotFoundError(path)
 data=q.read_bytes();return {'path':str(q),'length':len(data),'sha256':hashlib.sha256(data).hexdigest()}
projects_out=[];all_id={}
for i,m in enumerate(starts):
 block=text[m.start():starts[i+1].start() if i+1<len(starts) else len(text)];end=block.find('Выполнение задачи "Csc" завершено');block=block[:end] if end>=0 else block
 name=prop(block,'ProjectName');csproj=byname.get(name)
 if not csproj: raise SystemExit(f'Cannot map Csc ProjectName {name!r} to MSBuildProjectFullPath')
 base=pathlib.Path(csproj).parent
 collections={}
 for kind in ['Sources','References','Analyzers','AnalyzerConfigFiles','AdditionalFiles','EmbeddedFiles']:
  values=items(block,kind); resolved=[]
  for value in values:
   q=pathlib.Path(value) if pathlib.Path(value).is_absolute() else base/value
   q=q.resolve();ident=identity(q);all_id[str(q).lower()]=ident;resolved.append(ident)
  collections[kind]=resolved
 project_hash=identity(pathlib.Path(csproj).resolve())
 projects_out.append({'taskId':m.group(1),'projectName':name,'project':project_hash,'properties':{key:prop(block,key) for key in ['OutputAssembly','OutputRefAssembly','DefineConstants','LangVersion','Nullable','AllowUnsafeBlocks','Optimize','CheckForOverflowUnderflow','EmitDebugInformation','TreatWarningsAsErrors','HighEntropyVA','InterceptorsPreviewNamespaces']},'rawTaskParameters':raw_task_parameters(block),'inputs':collections,'counts':{key:len(value) for key,value in collections.items()}})
result={'schema':'circuitweave.msbuild-evaluated-csc-closure/v1','status':'PASS_CAPTURED_CSC_TASK_INPUTS_AND_CURRENT_BYTE_HASHES','buildLog':identity(logpath.resolve()),'buildLogCscTaskCount':len(starts),'targetRootProject':r'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\HybridCPU_ISE.csproj','scope':'Csc task parameter/source/reference/analyzer/config/additional/embedded-file paths are parsed from the pinned MSBuild diagnostic log; rawTaskParameters preserves every parsed parameter occurrence in order with scalar values or normalized nested block text. Listed input files are SHA256 hashed at capture time. This does not hash compiler-emitted source-generator outputs unless MSBuild explicitly passes them in Sources, and these are current filesystem hashes rather than historical compile-time hashes.','projects':projects_out,'uniqueInputFiles':len(all_id),'uniqueInputHashSetSha256':hashlib.sha256('\n'.join(f"{x['path']}\t{x['length']}\t{x['sha256']}" for x in sorted(all_id.values(),key=lambda y:y['path'].lower())).encode()).hexdigest(),'completeForLoggedCscTasks':True,'projectReferenceGraphProjects':sorted({x['projectName'] for x in projects_out})}
outmap={pathlib.Path(x['properties']['OutputAssembly']).name.lower():x['projectName'] for x in projects_out};edges=[]
for project in projects_out:
 for ref in project['inputs']['References']:
  name=pathlib.Path(ref['path']).name.lower()
  if name in outmap and outmap[name]!=project['projectName']: edges.append({'from':project['projectName'],'to':outmap[name],'referencePath':ref['path']})
result['compilerProjectReferenceEdges']=edges
result['generatorOutputCapture']='NOT_CAPTURED: Csc analyzer inputs are captured, but EmitCompilerGeneratedFiles was not enabled; compiler-emitted generated sources are not included in the Sources parameter.'
out=pathlib.Path(a.output);out.parent.mkdir(parents=True,exist_ok=True)
if out.exists():raise SystemExit(f'Immutable output already exists: {out}')
out.write_text(json.dumps(result,indent=2),encoding='utf-8');print(json.dumps({'output':str(out.resolve()),'projects':len(projects_out),'uniqueInputFiles':len(all_id),'inputHashSetSha256':result['uniqueInputHashSetSha256'],'sourceCounts':{x['projectName']:x['counts']['Sources'] for x in projects_out}},indent=2))


