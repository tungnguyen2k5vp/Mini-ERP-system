param(
    [ValidatePattern('^[A-Za-z0-9_.-]{2,32}$')][string]$Sku = 'VP-06-01',
    [ValidateRange(1, 65535)][int]$Port = 5168
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'local-env.ps1')
$settingsPath = Join-Path $MiniErpWork 'dev.env.json'
if (!(Test-Path -LiteralPath $settingsPath)) {
    throw 'Run local MiniErp setup before seeding the MES demo.'
}
try { $settings = Get-Content -LiteralPath $settingsPath -Raw -Encoding UTF8 | ConvertFrom-Json }
catch { throw 'Could not load local MiniErp credentials.' }
if (!$settings.AdminEmail -or !$settings.AdminPassword) { throw 'Local MiniErp credentials are missing.' }

$fixture = Join-Path $MiniErpRoot 'database/demo'
$csv = Join-Path $fixture 'mes-events.csv'
$expected = Get-Content -LiteralPath (Join-Path $fixture 'mes-expected.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if (@(Import-Csv -LiteralPath $csv -Encoding UTF8).Count -ne $expected.eventCount) {
    throw 'The MES CSV row count differs from the fixture.'
}

Add-Type -AssemblyName System.Net.Http
$handler = [Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$handler.UseProxy = $false
$handler.UseCookies = $false
$client = [Net.Http.HttpClient]::new($handler)

function Invoke-MesRequest([string]$Route, [Net.Http.HttpContent]$Content = $null) {
    $response = $null
    try {
        try {
            $response = if ($null -eq $Content) { $client.GetAsync($Route).GetAwaiter().GetResult() }
            else { $client.PostAsync($Route, $Content).GetAwaiter().GetResult() }
            $json = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        } catch { throw "HTTP request failed for $Route." }
        if (!$response.IsSuccessStatusCode) {
            $code = try { (ConvertFrom-Json -InputObject $json).code } catch { $null }
            $suffix = if ($code -match '^[a-zA-Z0-9_]+$') { " ($code)" } else { '' }
            throw "HTTP $([int]$response.StatusCode) for $Route$suffix."
        }
        try { ConvertFrom-Json -InputObject $json }
        catch { throw "Malformed JSON for $Route." }
    } finally {
        if ($null -ne $response) { $response.Dispose() }
    }
}

function Send-MesJson([string]$Route, [hashtable]$Body) {
    $content = [Net.Http.StringContent]::new((ConvertTo-Json -InputObject $Body -Compress), [Text.Encoding]::UTF8, 'application/json')
    try { Invoke-MesRequest $Route $content }
    finally { $content.Dispose() }
}

try {
    $client.BaseAddress = [Uri]"http://127.0.0.1:${Port}/api/v1/"
    $client.Timeout = [TimeSpan]::FromSeconds(60)
    $client.DefaultRequestHeaders.Add('Origin', 'http://localhost:5186')
    $client.DefaultRequestHeaders.Add('X-MiniErp-Session', '1')
    $session = Send-MesJson 'auth/login' @{ email = $settings.AdminEmail; password = $settings.AdminPassword }
    if ($session.accessToken -isnot [string] -or !$session.accessToken) { throw 'Login returned no access token.' }
    try { $client.DefaultRequestHeaders.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $session.accessToken) }
    catch { throw 'Login returned an invalid access token.' }

    $search = [Uri]::EscapeDataString($Sku)
    $products = Invoke-MesRequest "mes/products?search=$search&includeInactive=true&pageSize=50"
    $product = @($products.items | Where-Object sku -eq $Sku)
    if ($product.Count -ne 1) { throw "Product $Sku is unavailable. Seed the local catalog or select an existing SKU." }

    $detail = Send-MesJson 'mes/orders' @{
        requestId = 'b2e09f6e-5e20-4602-8f18-000000000000'
        productId = $product[0].id
        serials = @(1..$expected.serialCount | ForEach-Object { 'MES-DEMO-{0:D4}' -f $_ })
        note = 'MES quality demo v1'
    }
    $order = $detail.order
    $orderRoute = "mes/orders/$($order.id)"
    if ($order.status -eq 4) { throw "Demo order $($order.number) was cancelled." }
    if ($order.status -eq 1) { Send-MesJson "$orderRoute/release" @{ version = $order.version } | Out-Null }

    $content = [Net.Http.ByteArrayContent]::new([IO.File]::ReadAllBytes($csv))
    $content.Headers.ContentType = [Net.Http.Headers.MediaTypeHeaderValue]::Parse('text/csv; charset=utf-8')
    try { $batch = Invoke-MesRequest "$orderRoute/events/csv" $content }
    finally { $content.Dispose() }
    if ($batch.created + $batch.duplicates -ne $expected.eventCount -or $batch.results.Count -ne $expected.eventCount) {
        throw "Unexpected import totals for $($order.number)."
    }

    $vietnamOffset = [TimeSpan]::FromHours(7)
    $period = @($batch.results | ForEach-Object {
        ([DateTimeOffset]$_.event.recordedAtUtc).ToOffset($vietnamOffset).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
    } | Sort-Object -Unique)
    $from = $period[0]
    $to = $period[-1]
    $filter = "orderId=$($order.id)&from=$from&to=$to"
    $report = Invoke-MesRequest "mes/quality?$filter"
    $events = Invoke-MesRequest "mes/events?$filter&pageSize=1"
    if ($events.total -ne $expected.eventCount -or $report.releasedSerials -ne $expected.serialCount -or
        $report.completedSerials -ne $expected.completedSerials -or $report.wipSerials -ne $expected.wipSerials) {
        throw "The order and event totals differ from the fixture for $($order.number)."
    }
    foreach ($expectedStage in $expected.wip) {
        $actualWip = $report.wip | Where-Object stage -eq $expectedStage.stage
        if ($actualWip.waitingCount -ne $expectedStage.waitingCount -or $actualWip.failedCount -ne $expectedStage.failedCount) {
            throw "The WIP totals for stage $($expectedStage.stage) differ from the fixture."
        }
    }
    $inspection = $report.stages | Where-Object stage -eq 2
    foreach ($metric in $expected.inspection.PSObject.Properties) {
        if ($inspection.($metric.Name) -ne $metric.Value) { throw "Inspection metric $($metric.Name) differs from the fixture." }
    }

    [ordered]@{
        orderId = $order.id; orderNumber = $order.number; from = $from; to = $to
        created = $batch.created; duplicates = $batch.duplicates; events = $events.total
        completedSerials = $report.completedSerials; wipSerials = $report.wipSerials
        inspectionFpy = $inspection.firstPassYield; inspectionPassRate = $inspection.passRate
    } | ConvertTo-Json
} finally { $client.Dispose() }
