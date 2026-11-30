$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'local-env.ps1')
if (!$env:MINIERP_TEST_CONNECTION) { throw 'Set MINIERP_TEST_CONNECTION to the running preview test database.' }
try { Set-MiniErpLocalEnvironment -Test }
catch { throw 'Could not load the isolated MiniErp test connection and credentials.' }

Add-Type -AssemblyName System.Net.Http
$handler = [Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$handler.UseProxy = $false
$handler.UseCookies = $false
$client = [Net.Http.HttpClient]::new($handler)

function Read-Json([string]$route, [Net.Http.HttpContent]$content = $null) {
    $response = $null
    try {
        try {
            $watch = [Diagnostics.Stopwatch]::StartNew()
            $response = if ($null -eq $content) { $client.GetAsync($route).GetAwaiter().GetResult() }
            else { $client.PostAsync($route, $content).GetAwaiter().GetResult() }
            $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
            $watch.Stop()
        } catch { throw "HTTP request failed for $route." }
        if ([int]$response.StatusCode -ne 200) { throw "HTTP $([int]$response.StatusCode) for $route." }
        if ($response.Content.Headers.ContentEncoding.Count -ne 0) { throw "Encoded response for $route." }
        try {
            # Wrapping the response keeps a JSON array intact in Windows PowerShell.
            $json = ConvertFrom-Json -InputObject ('{"data":' + [Text.Encoding]::UTF8.GetString($bytes) + '}')
        } catch { throw "Malformed JSON for $route." }
        return @{ Data = $json.data; Bytes = $bytes.Length; Ms = $watch.Elapsed.TotalMilliseconds }
    } finally { if ($null -ne $response) { $response.Dispose() } }
}

try {
    $client.BaseAddress = [Uri]'http://127.0.0.1:5168/api/v1/'
    $client.Timeout = [TimeSpan]::FromSeconds(60)
    $client.DefaultRequestHeaders.Add('Origin', 'http://localhost:5186')
    $client.DefaultRequestHeaders.Add('X-MiniErp-Session', '1')
    $client.DefaultRequestHeaders.Add('Accept-Encoding', 'identity')
    $content = [Net.Http.StringContent]::new((ConvertTo-Json -Compress -InputObject @{
        email = $env:MINIERP_E2E_EMAIL; password = $env:MINIERP_E2E_PASSWORD
    }), [Text.Encoding]::UTF8, 'application/json')
    try { $session = (Read-Json 'auth/login' $content).Data }
    finally { $content.Dispose() }
    if ($session.accessToken -isnot [string] -or !$session.accessToken) { throw 'Login returned no access token.' }
    try { $client.DefaultRequestHeaders.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $session.accessToken) }
    catch { throw 'Login returned an invalid access token.' }

    $today = [DateTime]::UtcNow.AddHours(7).Date
    $from = $today.AddMonths(-6).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
    $to = $today.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
    $bi = "page=1&pageSize=25&from=$from&to=$to"
    $routes = [ordered]@{
        'assistant-status' = 'assistant/status'
        'assistant-knowledge' = 'assistant/knowledge'
        'assistant-conversations' = 'assistant/conversations?page=1&pageSize=10'
        'planning' = 'inventory/planning?page=1&pageSize=25'
        'bi-sales' = "reports/bi/sales?$bi&group=time&grain=day"
        'bi-purchasing' = "reports/bi/purchasing?$bi&group=supplier"
        'bi-warehouse' = "reports/bi/warehouse?$bi&group=position"
    }
    $results = foreach ($name in $routes.Keys) {
        $route = $routes[$name]
        $samples = foreach ($index in 1..22) {
            $result = Read-Json $route
            $data = $result.Data
            if ($name -eq 'assistant-status') {
                if ($data.enabled -isnot [bool] -or $data.enabled -or $data.configured -isnot [bool] -or
                    $data.modes -isnot [array]) { throw 'Expected a valid assistant status with the provider disabled.' }
            } elseif ($name -eq 'assistant-knowledge') {
                if ($data -isnot [array]) { throw "Expected a knowledge array for $route." }
            } else {
                $size = if ($name -eq 'assistant-conversations') { 10 } else { 25 }
                if ($data.items -isnot [array] -or $data.pageNumber -ne 1 -or $data.pageSize -ne $size -or
                    $data.total -isnot [int] -or $data.items.Count -ne [Math]::Min($size, $data.total)) {
                    throw "Invalid page for $route."
                }
                if ($name -like 'bi-*' -and ($data.from -ne $from -or $data.to -ne $to -or
                    $data.columns -isnot [array] -or $data.metrics -isnot [array])) { throw "Invalid BI report for $route." }
            }
            if ($index -gt 2) { $result }
        }
        $sorted = @($samples.Ms | Sort-Object)
        $sizeStats = $samples.Bytes | Measure-Object -Minimum -Maximum
        # Nearest rank for 20 samples uses ranks 10 and 19.
        [ordered]@{ name = $name; route = $route; p50Ms = [Math]::Round($sorted[9], 2)
            p95Ms = [Math]::Round($sorted[18], 2); minBytes = [long]$sizeStats.Minimum; maxBytes = [long]$sizeStats.Maximum }
    }
    $directory = Join-Path $MiniErpWork 'v3'
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $output = Join-Path $directory 'g-read-performance.json'
    [ordered]@{ from = $from; to = $to; warmups = 2; samples = 20; results = @($results) } |
        ConvertTo-Json -Depth 4 -Compress | Set-Content -LiteralPath $output -Encoding utf8
    Write-Output $output
} finally { $client.Dispose() }
