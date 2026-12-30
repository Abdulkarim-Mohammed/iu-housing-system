# يشغل اختبارات الخلفية على قواعد بيانات مؤقتة
. "$PSScriptRoot\start.ps1" -DbOnly
dotnet test "$PSScriptRoot\api\Housing.Tests" --nologo -v q
exit $LASTEXITCODE
