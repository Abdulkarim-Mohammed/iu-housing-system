# يجهز المشروع بعد تنزيله أول مرة: يتأكد من البرامج المطلوبة، ويحمل PostgreSQL داخل .tools
# لمن عنده ملف قاعدة البيانات المضغوط: setup.ps1 -PostgresZip مسار_الملف
param([string]$PostgresZip)
$ErrorActionPreference = 'Stop'
# حتى تظهر العربية سليمة في النافذة، ولوكيل الذكاء الاصطناعي الذي يقرأ المخرجات
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
$ProgressPreference = 'SilentlyContinue'
$root = $PSScriptRoot
$env:Path = "C:\Program Files\dotnet;C:\Program Files\nodejs;$env:Path"
$missing = @()

$sdk = if (Get-Command dotnet -ErrorAction SilentlyContinue) { dotnet --list-sdks | Where-Object { $_ -like '10.*' } }
if (-not $sdk) { $missing += 'Microsoft.DotNet.SDK.10' }
$node = if (Get-Command node -ErrorAction SilentlyContinue) { [version]((node -v).TrimStart('v')) }
if (-not $node -or $node -lt [version]'22.12.0') { $missing += 'OpenJS.NodeJS.LTS' }
# تحتاجه ملفات PostgreSQL، ولا يأتي معها
if (-not (Test-Path "$env:SystemRoot\System32\vcruntime140_1.dll")) { $missing += 'Microsoft.VCRedist.2015+.x64' }
if ($missing) {
    Write-Host 'برامج ناقصة. ثبتها بهذه الأوامر، ثم افتح نافذة جديدة وأعد تشغيل setup.ps1:' -ForegroundColor Yellow
    $missing | ForEach-Object { Write-Host "  winget install --id $_ -e" }
    exit 1
}

$pg = Join-Path $root '.tools\postgres'
if (-not (Test-Path "$pg\pgsql\bin\postgres.exe")) {
    New-Item -ItemType Directory -Force "$root\.tools" | Out-Null
    $zip = $PostgresZip
    if (-not $zip) {
        $zip = Join-Path $root '.tools\postgres.zip'
        Write-Host 'تحميل PostgreSQL 17.12 من موقعه الرسمي، نحو 370 ميجابايت...'
        Invoke-WebRequest 'https://get.enterprisedb.com/postgresql/postgresql-17.12-1-windows-x64-binaries.zip' -OutFile $zip -UseBasicParsing
    }
    Write-Host 'فك الضغط...'
    # المطلوب ثلاثة مجلدات فقط، والباقي أدوات لا نستخدمها
    $tmp = Join-Path $root '.tools\postgres.partial'
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
    New-Item -ItemType Directory $tmp | Out-Null
    & "$env:SystemRoot\System32\tar.exe" -xf $zip -C $tmp pgsql/bin pgsql/lib pgsql/share
    if ($LASTEXITCODE -ne 0) { throw 'فشل فك الضغط. أعد تشغيل setup.ps1 لتحميل الملف من جديد.' }
    if (Test-Path $pg) { Remove-Item $pg -Recurse -Force }
    Move-Item $tmp $pg
    if (-not $PostgresZip) { Remove-Item $zip }
}
Write-Host 'اكتمل التجهيز. شغل النظام الآن بملف start.ps1' -ForegroundColor Green
