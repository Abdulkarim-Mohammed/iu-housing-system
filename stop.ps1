# يوقف قاعدة البيانات المحلية لهذا المشروع فقط
& "$PSScriptRoot\.tools\postgres\pgsql\bin\pg_ctl.exe" -D "$PSScriptRoot\.tools\pgdata" stop -m fast
