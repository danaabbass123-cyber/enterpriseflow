$url = 'http://localhost:5233/openapi/v1.json'
$r = Invoke-WebRequest -Uri $url -UseBasicParsing
'Status: ' + $r.StatusCode
$names = 'X-Content-Type-Options', 'X-Frame-Options', 'Referrer-Policy', 'Permissions-Policy', 'Cross-Origin-Opener-Policy', 'Content-Security-Policy', 'Server'
foreach ($name in $names) {
    $value = $r.Headers[$name]
    if (-not $value) { $value = '(none)' }
    '{0,-28} {1}' -f $name, $value
}
$doc = $r.Content | ConvertFrom-Json
''
'API title:        ' + $doc.info.title
'Documented paths: ' + ($doc.paths.PSObject.Properties | Measure-Object).Count