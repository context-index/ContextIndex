from pathlib import Path
import json,xml.etree.ElementTree as ET,sqlite3,re,subprocess,tempfile
from html.parser import HTMLParser
r=Path('/mnt/data/contextindex_work/ContextIndex')
checks=[]
def check(label,fn):
 try: fn();checks.append((label,'PASS'))
 except Exception as e: checks.append((label,'FAIL '+str(e)))
check('JSON configuration and API',lambda:[json.loads(f.read_text()) for f in r.rglob('*.json')])
check('XML csproj',lambda:[ET.parse(f) for f in r.rglob('*.csproj')])
check('Browser JS syntax',lambda:subprocess.run(['node','--check',str(r/'src/ContextIndex.Web/wwwroot/app.js')],check=True,capture_output=True))
class Html(HTMLParser): pass
check('Web HTML parse',lambda:Html().feed((r/'src/ContextIndex.Web/wwwroot/index.html').read_text()))
def check_api():
 o=json.loads((r/'src/ContextIndex.Web/api/openapi.json').read_text())
 assert '/api/hierarchy' in o['paths']
 assert any(p['name']=='mode' for p in o['paths']['/api/search']['get']['parameters'])
check('OpenAPI new routes and modes',check_api)
def check_security():
 txt=(r/'src/ContextIndex.Web/Program.cs').read_text()
 assert 'AuthenticationType == "ApiKey"' in txt
 for s in ('"/api/hierarchy"','"/api/search"','"/api/document"'):assert s in txt
 assert 'return Results.StatusCode(StatusCodes.Status403Forbidden)' in txt
check('API-key read-only guard present',check_security)
def check_adapters():
 for name in ('SqliteKnowledgeStore','PostgresKnowledgeStore'):
  s=(r/f'src/ContextIndex.Infrastructure/{name}.cs').read_text()
  for v in ('ISearchModeStore','IHierarchyStore','ListHierarchyAsync','SearchWithModeAsync','mode == "keyword"','mode == "semantic"'):assert v in s,(name,v)
check('Both storage adapters implement retrieval modes',check_adapters)
def check_mcp():
 s=(r/'src/ContextIndex.Mcp/Program.cs').read_text()
 for v in ('get_document_hierarchy','SearchWithModeAsync','ListHierarchyAsync'):assert v in s
check('MCP exposes hierarchy and search mode',check_mcp)
def check_hierarchy():
 s=(r/'src/ContextIndex.Application/DocumentationHierarchy.cs').read_text()
 for v in ('MissingParent','AmbiguousParent','ProjectId','ParentDocumentIds'):assert v in s
check('Hierarchy metadata source present',check_hierarchy)
def check_sqlite():
 s=(r/'src/ContextIndex.Infrastructure/SqliteKnowledgeStore.cs').read_text()
 m=re.search(r'cmd\.CommandText\s*=\s*"""(.*?)"""\s*;',s,re.S)
 assert m,'DDL not found';sql=m.group(1)
 with sqlite3.connect(':memory:') as db:
  db.executescript('PRAGMA foreign_keys=ON;'+sql)
  db.execute("INSERT INTO documents(id,project_id,path,title,numbering,content,sha256,updated_at) VALUES('a','p','docs/a.md','A','1','hello token','h','2026-01-01')")
  db.execute("INSERT INTO chunks(id,document_id,project_id,text,start_line,end_line) VALUES('c','a','p','hello token',1,1)")
  assert db.execute("SELECT COUNT(*) FROM chunks_fts WHERE chunks_fts MATCH 'hello'").fetchone()[0]==1
  db.execute("DELETE FROM chunks WHERE id='c'")
  assert db.execute("SELECT COUNT(*) FROM chunks_fts WHERE chunks_fts MATCH 'hello'").fetchone()[0]==0
check('SQLite real schema FTS5 insert/delete',check_sqlite)
for name,status in checks:print(f'{status:<12} {name}')
print(f'Checks: {sum(v=="PASS" for _,v in checks)}/{len(checks)} passed (STATIC/SQLite checks only; NO .NET BUILD)')
if any(v!='PASS' for _,v in checks):raise SystemExit(1)
