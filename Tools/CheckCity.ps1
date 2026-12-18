param([string]$Editor = "C:/Program Files/Unity/Hub/Editor/6000.6.5f1/Editor/Data")
$ErrorActionPreference = 'Stop'
$sdk = "$Editor/DotNetSdk"
$compiler = Get-ChildItem "$sdk/sdk/*/Roslyn/bincore/csc.dll" | Select-Object -First 1
$framework = Get-ChildItem "$sdk/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0" | Select-Object -First 1
$folder = New-Item -ItemType Directory -Force "$PSScriptRoot/../Temp/CityChecks"
$core = "$Editor/Managed/UnityEngine/UnityEngine.CoreModule.dll"
Copy-Item $core $folder.FullName
$refs = Get-ChildItem $framework.FullName -Filter '*.dll' | ForEach-Object { "-r:$($_.FullName)" }
@'
using System;
using Bumbua;
class CheckCity
{
    static void Main()
    {
        var city = new CityLayout();
        for (int i=0; i<city.blocks; i++)
        for (int j=0; j<city.blocks; j++)
        for (int c=0; c<4; c++)
        {
            var a = city.SidewalkCorner(i,j,c);
            var b = city.SidewalkCorner(i,j,c+1);
            if (!city.BlockRect(i,j).Contains(new UnityEngine.Vector2(a.x,a.z)) ||
                a.y != city.curbHeight || (a.x == b.x) == (a.z == b.z))
                throw new Exception($"Invalid sidewalk {i}, {j}, corner {c}");
        }
        for (int i=0; i<4; i++)
        {
            var p = city.Checkpoint(i);
            if (!city.InsideCity(p) || city.GroundHeight(p) != 0 || !p.Equals(city.Checkpoint(i+4)))
                throw new Exception($"Invalid checkpoint {i}");
            for (int j=0; j<i; j++)
                if ((p-city.Checkpoint(j)).sqrMagnitude <= 400)
                    throw new Exception("Overlapping checkpoints");
        }
        Console.WriteLine("Passed all sidewalk and checkpoint checks.");
    }
}
'@ | Set-Content "$folder/Check.cs"
'{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' | Set-Content "$folder/Check.runtimeconfig.json"
& "$sdk/dotnet.exe" $compiler.FullName /nologo $refs "-r:$core" "-out:$folder/Check.dll" "$folder/Check.cs" "$PSScriptRoot/../Assets/Game/Scripts/World/CityLayout.cs"
if ($LASTEXITCODE) { throw "Check compilation failed" }
& "$sdk/dotnet.exe" "$folder/Check.dll"
if ($LASTEXITCODE) { throw "City checks failed" }
