# Downloads CC0 assets from Poly Haven (https://polyhaven.com, licence: CC0 1.0) into ThirdParty/PolyHaven/raw.
# Usage: powershell -File Tools/assets/fetch_polyhaven.ps1 [-List Tools/assets/polyhaven_assets.txt]
# List format, one per line:  model <id> <res>   or   texture <id> <res>     (res: 1k, 2k, 4k)
param(
    [string]$List = "$PSScriptRoot/polyhaven_assets.txt",
    [string]$Out = "$PSScriptRoot/../../ThirdParty/PolyHaven/raw"
)
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$ua = "asset-fetch/1.0"
New-Item -ItemType Directory -Force $Out | Out-Null

function Get-File($url, $dest) {
    if (Test-Path $dest) { return }
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    Invoke-WebRequest -UseBasicParsing -UserAgent $ua -Uri $url -OutFile $dest
}

foreach ($line in Get-Content $List) {
    $line = $line.Trim()
    if ($line -eq "" -or $line.StartsWith("#")) { continue }
    $kind, $id, $res = $line -split "\s+"
    $dir = Join-Path $Out $id
    $files = (Invoke-WebRequest -UseBasicParsing -UserAgent $ua -Uri "https://api.polyhaven.com/files/$id").Content | ConvertFrom-Json
    if ($kind -eq "model") {
        $g = $files.gltf.$res.gltf
        Get-File $g.url (Join-Path $dir "$id.gltf")
        foreach ($p in $g.include.PSObject.Properties) { Get-File $p.Value.url (Join-Path $dir $p.Name) }
    } else {
        foreach ($map in @("Diffuse", "nor_gl", "arm")) {
            $entry = $files.$map.$res.jpg
            if ($entry) { Get-File $entry.url (Join-Path $dir ("{0}_{1}_{2}.jpg" -f $id, $map.ToLower(), $res)) }
        }
    }
    Write-Output "ok $kind $id $res"
}
