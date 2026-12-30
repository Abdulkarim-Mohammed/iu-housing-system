# يشغل قاعدة البيانات المحلية ثم النظام على http://localhost:5080
param([switch]$DbOnly, [switch]$Reset)
$ErrorActionPreference = 'Stop'
# حتى تظهر العربية سليمة في النافذة، ولوكيل الذكاء الاصطناعي الذي يقرأ المخرجات
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
$root = $PSScriptRoot
$bin = Join-Path $root '.tools\postgres\pgsql\bin'
$data = Join-Path $root '.tools\pgdata'
$pwFile = Join-Path $root '.tools\db-password.txt'
$port = 54329
$env:Path = "C:\Program Files\dotnet;C:\Program Files\nodejs;$env:Path"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

# يفعل الفحص الذي يمنع أي كوميت فيه اسم غير صاحبه
if ((Test-Path "$root\.git") -and (Get-Command git -ErrorAction SilentlyContinue)) { git -C $root config core.hooksPath .githooks }
if (-not (Test-Path "$bin\postgres.exe")) { throw 'شغل setup.ps1 أولا، فهو يجهز قاعدة البيانات.' }
if (-not (Test-Path (Join-Path $data 'PG_VERSION'))) {
    # كلمة مرور معلنة عمدا: البيانات وهمية، والقاعدة لا تقبل الاتصال إلا من الجهاز نفسه
    [IO.File]::WriteAllText($pwFile, 'housing-demo')
    & "$bin\initdb.exe" -D $data -U housing --pwfile=$pwFile -A scram-sha-256 -E UTF8 --locale=C | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'initdb failed' }
}
$env:PGPASSWORD = [IO.File]::ReadAllText($pwFile).Trim()
& "$bin\pg_isready.exe" -q -h 127.0.0.1 -p $port
if ($LASTEXITCODE -ne 0) {
    Start-Process "$bin\pg_ctl.exe" -WindowStyle Hidden -ArgumentList "-D `"$data`" -l `"$root\.tools\postgres.log`" -o `"-p $port -h 127.0.0.1`" start"
    foreach ($i in 1..40) { Start-Sleep -Milliseconds 500; & "$bin\pg_isready.exe" -q -h 127.0.0.1 -p $port; if ($LASTEXITCODE -eq 0) { break } }
    if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL did not start. See .tools\postgres.log' }
}
$env:ConnectionStrings__Housing = "Host=127.0.0.1;Port=$port;Username=housing;Password=$env:PGPASSWORD;Database=housing"
# -Reset يعيد البيانات الوهمية إلى حالتها الأولى
if ($Reset) { & "$bin\dropdb.exe" --if-exists --force -h 127.0.0.1 -p $port -U housing housing }
if ($DbOnly) { return }
# تُبنى الواجهة أول مرة، وبعد أي تعديل فيها، ومنه ما يصل من GitHub
$built = Get-Item "$root\api\Housing.Api\wwwroot\index.html" -ErrorAction SilentlyContinue
$newest = Get-ChildItem "$root\web\src", "$root\web\public", "$root\web\index.html", "$root\web\package-lock.json", "$root\web\vite.config.ts" -Recurse -File | Sort-Object LastWriteTime | Select-Object -Last 1
if (-not $built -or $newest.LastWriteTime -gt $built.LastWriteTime) {
    Push-Location "$root\web"
    try {
        npm install; if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }
        npm run build; if ($LASTEXITCODE -ne 0) { throw 'npm run build failed' }
    } finally { Pop-Location }
}
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project "$root\api\Housing.Api" --no-launch-profile --urls http://localhost:5080
