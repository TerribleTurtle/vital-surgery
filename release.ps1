#Requires -Version 7.0
<#
.SYNOPSIS
    Validates, builds, tests, packages, and optionally publishes unified Vital Surgery releases for SPT 5.0.x and SPT 4.1.x.
.DESCRIPTION
    Supports local Forge-compliant packaging (-PackageOnly) for both tracks or a single track, and unified GitHub Release publishing:
    1. Selects target track(s) via -Target (All default, or Spt50 / Spt41).
    2. Verifies shared SemVer in Directory.Build.props (no per-project overrides), Forge Mod::GUID_REGEX and GUID/Name parity across both PluginInfo.cs files, bug_report.yml, README.md, and CHANGELOG.md.
    3. Runs Release build(s) and unit tests (unless -SkipTests is passed).
    4. Verifies compiled DLL PE metadata (AssemblyVersion, FileVersion, ProductVersion) for each plugin DLL and VitalSurgery.Core.dll, plus compiled [BepInPlugin] custom attribute metadata (Guid, Name, Version).
    5. Creates and re-verifies ordinally sorted deterministic POSIX-path VitalSurgery-<Version>-spt5.0.zip and/or VitalSurgery-<Version>-spt4.1.zip archives.
    6. When not -PackageOnly, requires -Target All, verifies clean git state, and publishes/updates one GitHub Release containing both archives via gh CLI.
#>
param(
    [ValidateSet("All", "Spt50", "Spt41")]
    [string]$Target = "All",
    [switch]$PackageOnly,
    [switch]$SkipTests,
    [switch]$Overwrite,
    [string]$TagName,
    [string]$OutputDir
)

$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $false

Add-Type -AssemblyName System.Reflection.Metadata

function Get-BepInPluginAttributeMetadata {
    param(
        [Parameter(Mandatory = $true)]
        [string]$AssemblyPath
    )

    $found = [System.Collections.Generic.List[PSCustomObject]]::new()
    $stream = [System.IO.File]::OpenRead($AssemblyPath)
    try {
        $peReader = [System.Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $mdReader = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($peReader)
            foreach ($caHandle in $mdReader.CustomAttributes) {
                $ca = $mdReader.GetCustomAttribute($caHandle)
                if ($ca.Constructor.Kind -ne [System.Reflection.Metadata.HandleKind]::MemberReference) {
                    continue
                }

                $memberRefHandle = [System.Reflection.Metadata.MemberReferenceHandle]::op_Explicit($ca.Constructor)
                $memberRef = $mdReader.GetMemberReference($memberRefHandle)
                if ($memberRef.Parent.Kind -ne [System.Reflection.Metadata.HandleKind]::TypeReference) {
                    continue
                }

                $typeRefHandle = [System.Reflection.Metadata.TypeReferenceHandle]::op_Explicit($memberRef.Parent)
                $typeRef = $mdReader.GetTypeReference($typeRefHandle)
                $typeNamespace = $mdReader.GetString($typeRef.Namespace)
                $typeName = $mdReader.GetString($typeRef.Name)
                if ($typeNamespace -ne "BepInEx" -or $typeName -ne "BepInPlugin") {
                    continue
                }

                $blob = $mdReader.GetBlobReader($ca.Value)
                $prolog = $blob.ReadUInt16()
                if ($prolog -ne 0x0001) {
                    throw "Invalid custom attribute prolog 0x$($prolog.ToString('X4')) on BepInPlugin in '$AssemblyPath'."
                }

                $found.Add([PSCustomObject]@{
                    Guid    = $blob.ReadSerializedString()
                    Name    = $blob.ReadSerializedString()
                    Version = $blob.ReadSerializedString()
                })
            }
        } finally {
            $peReader.Dispose()
        }
    } finally {
        $stream.Dispose()
    }

    return $found.ToArray()
}

$repoRoot = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($repoRoot)) {
    $repoRoot = (Get-Location).ProviderPath
}

if (-not $PackageOnly -and $Target -ne "All") {
    throw "Publishing a unified GitHub Release requires -Target All so both spt5.0 and spt4.1 archives are uploaded together. Pass -PackageOnly to package a single target."
}

$allTracks = @(
    [PSCustomObject]@{
        Key         = "Spt50"
        ProjectName = "VitalSurgery.Spt50"
        Tfm         = "net10.0"
        ZipSuffix   = "spt5.0"
    },
    [PSCustomObject]@{
        Key         = "Spt41"
        ProjectName = "VitalSurgery.Spt41"
        Tfm         = "netstandard2.1"
        ZipSuffix   = "spt4.1"
    }
)

$selectedTracks = if ($Target -eq "All") {
    $allTracks
} else {
    @($allTracks | Where-Object { $_.Key -eq $Target })
}

$propsPath = [System.IO.Path]::Combine($repoRoot, "Directory.Build.props")
$testProjectPath = [System.IO.Path]::Combine($repoRoot, "tests", "VitalSurgery.Core.Tests", "VitalSurgery.Core.Tests.csproj")
$readmePath = [System.IO.Path]::Combine($repoRoot, "README.md")
$changelogPath = [System.IO.Path]::Combine($repoRoot, "CHANGELOG.md")
$licensePath = [System.IO.Path]::Combine($repoRoot, "LICENSE")
$bugReportTemplatePath = [System.IO.Path]::Combine($repoRoot, ".github", "ISSUE_TEMPLATE", "bug_report.yml")

$semverPattern = '^(\d+\.\d+\.\d+)$'
$forgeGuidPattern = '^[a-z0-9-]+(\.[a-z0-9-]+)*$'

$requiredPaths = [System.Collections.Generic.List[string]]::new()
foreach ($p in @($propsPath, $testProjectPath, $readmePath, $changelogPath, $licensePath, $bugReportTemplatePath)) {
    $requiredPaths.Add($p)
}
foreach ($track in $allTracks) {
    $requiredPaths.Add([System.IO.Path]::Combine($repoRoot, "src", $track.ProjectName, "$($track.ProjectName).csproj"))
    $requiredPaths.Add([System.IO.Path]::Combine($repoRoot, "src", $track.ProjectName, "PluginInfo.cs"))
}
foreach ($requiredPath in $requiredPaths) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "Required file not found: '$requiredPath'"
    }
}

# 1. Read and validate shared version + GUID/Name parity across both tracks
[xml]$propsXml = [System.IO.File]::ReadAllText($propsPath, [System.Text.Encoding]::UTF8)
$version = ([string]($propsXml.Project.PropertyGroup.Version | Select-Object -First 1)).Trim()
$assemblyVersion = ([string]($propsXml.Project.PropertyGroup.AssemblyVersion | Select-Object -First 1)).Trim()
$fileVersion = ([string]($propsXml.Project.PropertyGroup.FileVersion | Select-Object -First 1)).Trim()

if ($version -notmatch $semverPattern) {
    throw "Invalid <Version> '$version' in Directory.Build.props (expected bare SemVer X.Y.Z for Forge compatibility)."
}
if ($assemblyVersion -ne "$version.0" -and $assemblyVersion -ne '$(Version).0') {
    throw "<AssemblyVersion> '$assemblyVersion' in Directory.Build.props must equal '$version.0' or '`$(Version).0'."
}
if ($fileVersion -ne "$version.0" -and $fileVersion -ne '$(Version).0') {
    throw "<FileVersion> '$fileVersion' in Directory.Build.props must equal '$version.0' or '`$(Version).0'."
}

$modGuid = $null
$modName = $null
foreach ($track in $allTracks) {
    $trackCsprojPath = [System.IO.Path]::Combine($repoRoot, "src", $track.ProjectName, "$($track.ProjectName).csproj")
    [xml]$trackCsprojXml = [System.IO.File]::ReadAllText($trackCsprojPath, [System.Text.Encoding]::UTF8)
    foreach ($verProp in @("Version", "AssemblyVersion", "FileVersion")) {
        $overrideNodes = $trackCsprojXml.SelectNodes("//PropertyGroup/$verProp")
        if ($null -ne $overrideNodes -and $overrideNodes.Count -gt 0) {
            throw "$($track.ProjectName).csproj must not override <$verProp>; keep the shared version in Directory.Build.props."
        }
    }

    $trackPluginInfoPath = [System.IO.Path]::Combine($repoRoot, "src", $track.ProjectName, "PluginInfo.cs")
    $pluginInfoText = [System.IO.File]::ReadAllText($trackPluginInfoPath, [System.Text.Encoding]::UTF8)
    $guidMatch = [regex]::Match($pluginInfoText, 'public const string Guid\s*=\s*"([^"]+)";')
    $nameMatch = [regex]::Match($pluginInfoText, 'public const string Name\s*=\s*"([^"]+)";')
    if (-not $guidMatch.Success -or -not $nameMatch.Success) {
        throw "Could not parse Guid and Name constants from '$trackPluginInfoPath'."
    }
    if ([regex]::IsMatch($pluginInfoText, 'public const string Version\s*=')) {
        throw "'$trackPluginInfoPath' must not hardcode Version; let Directory.Build.props generate PluginInfo.Version."
    }

    $trackGuid = $guidMatch.Groups[1].Value.Trim()
    $trackName = $nameMatch.Groups[1].Value.Trim()
    if ($trackGuid -notmatch $forgeGuidPattern) {
        throw "PluginInfo.Guid '$trackGuid' in '$trackPluginInfoPath' does not match Forge Mod::GUID_REGEX ('$forgeGuidPattern')."
    }
    if ($null -eq $modGuid) {
        $modGuid = $trackGuid
        $modName = $trackName
    } else {
        if ($trackGuid -ne $modGuid) {
            throw "PluginInfo.Guid mismatch across tracks: '$modGuid' vs '$trackGuid'."
        }
        if ($trackName -ne $modName) {
            throw "PluginInfo.Name mismatch across tracks: '$modName' vs '$trackName'."
        }
    }
}

$bugReportText = [System.IO.File]::ReadAllText($bugReportTemplatePath, [System.Text.Encoding]::UTF8)
$bugVerMatch = [regex]::Match($bugReportText, '(?ms)^\s*id:\s*mod-version\s*\r?\n(?:(?!^\s*-\s*type:).)*?^\s*placeholder:\s*"([^"]+)"')
if (-not $bugVerMatch.Success -or $bugVerMatch.Groups[1].Value.Trim() -ne $version) {
    throw "bug_report.yml mod-version placeholder does not match '$version'."
}

$readmeText = [System.IO.File]::ReadAllText($readmePath, [System.Text.Encoding]::UTF8)
foreach ($track in $allTracks) {
    $expectedZipName = "VitalSurgery-$version-$($track.ZipSuffix).zip"
    if (-not $readmeText.Contains($expectedZipName, [System.StringComparison]::Ordinal)) {
        throw "README.md does not reference expected archive filename '$expectedZipName'."
    }
}

$changelogText = [System.IO.File]::ReadAllText($changelogPath, [System.Text.Encoding]::UTF8)
$escapedVer = [regex]::Escape($version)
$changelogHeaderMatches = [regex]::Matches($changelogText, "(?m)^## \[$escapedVer\](?:\s|$)")
if ($changelogHeaderMatches.Count -ne 1) {
    throw "CHANGELOG.md must contain exactly one '## [$version]' section (found $($changelogHeaderMatches.Count))."
}

$sectionStart = $changelogHeaderMatches[0].Index + $changelogHeaderMatches[0].Length
$nextHeaderMatch = [regex]::Match($changelogText.Substring($sectionStart), '(?m)^## \[')
$releaseNotesBody = if ($nextHeaderMatch.Success) {
    $changelogText.Substring($sectionStart, $nextHeaderMatch.Index).Trim()
} else {
    $changelogText.Substring($sectionStart).Trim()
}
if ([string]::IsNullOrWhiteSpace($releaseNotesBody) -or $releaseNotesBody.Contains("<!-- TODO", [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "CHANGELOG.md section '## [$version]' is empty or still contains a TODO placeholder."
}

$effectiveTag = if ([string]::IsNullOrWhiteSpace($TagName)) { "v$version" } else { $TagName.Trim() }
if ($effectiveTag -ne "v$version" -and $effectiveTag -ne $version) {
    throw "TagName '$effectiveTag' does not match version '$version' (expected 'v$version' or '$version')."
}

$targetLabel = ($selectedTracks | ForEach-Object { $_.Key }) -join ", "
Write-Host "Validated Vital Surgery v$version ($targetLabel, GUID: $modGuid)."

# 2. Build selected track(s) & run Core unit tests
foreach ($track in $selectedTracks) {
    $pluginProjectPath = [System.IO.Path]::Combine($repoRoot, "src", $track.ProjectName, "$($track.ProjectName).csproj")
    Write-Host "Building $($track.ProjectName).csproj (Release, shared Version=$version)..."
    & dotnet build $pluginProjectPath -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build failed for $($track.ProjectName) with exit code $LASTEXITCODE."
    }
}

if (-not $SkipTests) {
    Write-Host "Running VitalSurgery.Core.Tests (Release)..."
    & dotnet test $testProjectPath -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test failed with exit code $LASTEXITCODE."
    }
}

# 3. Verify PE + [BepInPlugin] metadata and package deterministic POSIX zips
$resolvedOutputDir = if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    [System.IO.Path]::Combine($repoRoot, "dist")
} else {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
}
if (-not (Test-Path -LiteralPath $resolvedOutputDir)) {
    [void](New-Item -ItemType Directory -Path $resolvedOutputDir -Force)
}

$deterministicZipEpoch = [System.DateTimeOffset]::new(2026, 1, 1, 0, 0, 0, [System.TimeSpan]::Zero)
$packagedZips = [System.Collections.Generic.List[string]]::new()

foreach ($track in $selectedTracks) {
    $pluginDllName = "$($track.ProjectName).dll"
    $buildOutDir = [System.IO.Path]::Combine($repoRoot, "src", $track.ProjectName, "bin", "Release", $track.Tfm)
    $pluginDllPath = [System.IO.Path]::Combine($buildOutDir, $pluginDllName)
    $coreDllPath = [System.IO.Path]::Combine($buildOutDir, "VitalSurgery.Core.dll")

    foreach ($dllPath in @($pluginDllPath, $coreDllPath)) {
        if (-not (Test-Path -LiteralPath $dllPath -PathType Leaf)) {
            throw "Expected compiled assembly not found: '$dllPath'"
        }
        $asmName = [System.Reflection.AssemblyName]::GetAssemblyName($dllPath)
        if ($null -eq $asmName.Version -or "$($asmName.Version.Major).$($asmName.Version.Minor).$($asmName.Version.Build)" -ne $version) {
            throw "AssemblyVersion '$($asmName.Version)' in '$dllPath' does not match '$version'."
        }
        $fileVerInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dllPath)
        $fileVerCore = "$($fileVerInfo.FileMajorPart).$($fileVerInfo.FileMinorPart).$($fileVerInfo.FileBuildPart)"
        if ($fileVerCore -ne $version) {
            throw "FileVersion '$($fileVerInfo.FileVersion)' in '$dllPath' does not match '$version'."
        }
        $productVer = if ($null -ne $fileVerInfo.ProductVersion) { $fileVerInfo.ProductVersion.Trim() } else { "" }
        if ($productVer -ne $version -and -not $productVer.StartsWith("$version+", [System.StringComparison]::Ordinal)) {
            throw "ProductVersion '$productVer' in '$dllPath' does not match '$version'."
        }
    }

    $bepInPluginAttrs = @(Get-BepInPluginAttributeMetadata -AssemblyPath $pluginDllPath)
    if ($bepInPluginAttrs.Count -ne 1) {
        throw "Expected exactly 1 [BepInPlugin] attribute in '$pluginDllPath' (found $($bepInPluginAttrs.Count))."
    }
    $attr = $bepInPluginAttrs[0]
    if ($attr.Guid -ne $modGuid) {
        throw "[BepInPlugin] Guid '$($attr.Guid)' in '$pluginDllPath' does not match '$modGuid'."
    }
    if ($attr.Name -ne $modName) {
        throw "[BepInPlugin] Name '$($attr.Name)' in '$pluginDllPath' does not match '$modName'."
    }
    if ($attr.Version -ne $version) {
        throw "[BepInPlugin] Version '$($attr.Version)' in '$pluginDllPath' does not match '$version'."
    }
    Write-Host "Verified PE + [BepInPlugin] metadata for $pluginDllName (v$($attr.Version), GUID: $($attr.Guid))."

    $zipName = "VitalSurgery-$version-$($track.ZipSuffix).zip"
    $resolvedZipPath = [System.IO.Path]::Combine($resolvedOutputDir, $zipName)
    if (Test-Path -LiteralPath $resolvedZipPath) {
        Remove-Item -LiteralPath $resolvedZipPath -Force
    }

    $entryPairs = [System.Collections.Generic.List[PSCustomObject]]::new()
    $entryPairs.Add([PSCustomObject]@{ FullName = $licensePath;   EntryName = "BepInEx/plugins/VitalSurgery/LICENSE" })
    $entryPairs.Add([PSCustomObject]@{ FullName = $coreDllPath;   EntryName = "BepInEx/plugins/VitalSurgery/VitalSurgery.Core.dll" })
    $entryPairs.Add([PSCustomObject]@{ FullName = $pluginDllPath; EntryName = "BepInEx/plugins/VitalSurgery/$pluginDllName" })
    $entryPairs.Sort([System.Comparison[PSCustomObject]]{
        param($a, $b)
        [System.StringComparer]::Ordinal.Compare($a.EntryName, $b.EntryName)
    })

    $expectedEntries = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    foreach ($pair in $entryPairs) {
        [void]$expectedEntries.Add($pair.EntryName)
    }

    Write-Host "Creating deterministic POSIX zip archive at $resolvedZipPath..."
    $zipStream = [System.IO.File]::Open($resolvedZipPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    try {
        $archive = [System.IO.Compression.ZipArchive]::new($zipStream, [System.IO.Compression.ZipArchiveMode]::Create, $false)
        try {
            foreach ($pair in $entryPairs) {
                $entry = $archive.CreateEntry($pair.EntryName, [System.IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = $deterministicZipEpoch
                $srcStream = [System.IO.File]::OpenRead($pair.FullName)
                try {
                    $dstStream = $entry.Open()
                    try {
                        $srcStream.CopyTo($dstStream)
                    } finally {
                        $dstStream.Dispose()
                    }
                } finally {
                    $srcStream.Dispose()
                }
            }
        } finally {
            $archive.Dispose()
        }
    } finally {
        $zipStream.Dispose()
    }

    $verifyArchive = [System.IO.Compression.ZipFile]::OpenRead($resolvedZipPath)
    try {
        if ($verifyArchive.Entries.Count -ne $expectedEntries.Count) {
            throw "Zip verification failed: expected $($expectedEntries.Count) entries, got $($verifyArchive.Entries.Count)."
        }
        $seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
        $prevName = $null
        foreach ($entry in $verifyArchive.Entries) {
            if ($entry.FullName.Contains('\')) {
                throw "Zip verification failed: backslash in entry '$($entry.FullName)'."
            }
            if (-not $expectedEntries.Contains($entry.FullName)) {
                throw "Zip verification failed: unexpected entry '$($entry.FullName)'."
            }
            if ($entry.Length -le 0) {
                throw "Zip verification failed: empty entry '$($entry.FullName)'."
            }
            if ($null -ne $prevName -and [System.StringComparer]::Ordinal.Compare($prevName, $entry.FullName) -ge 0) {
                throw "Zip verification failed: entries are not ordinally sorted ('$prevName' before '$($entry.FullName)')."
            }
            $prevName = $entry.FullName
            [void]$seen.Add($entry.FullName)
        }
        if ($seen.Count -ne $expectedEntries.Count) {
            throw "Zip verification failed: missing entries."
        }
    } finally {
        $verifyArchive.Dispose()
    }

    $sha256 = (Get-FileHash -LiteralPath $resolvedZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "Packaged and verified $resolvedZipPath ($($expectedEntries.Count) POSIX entries, SHA-256: $sha256)."
    $packagedZips.Add($resolvedZipPath)
}

if ($PackageOnly) {
    Write-Host "PackageOnly switch set; skipping GitHub Release upload."
    exit 0
}

# 4. Publish unified GitHub Release with both SPT 5.0 and SPT 4.1 archives
$dirtyStatus = (& git -C $repoRoot status --porcelain)
if ($LASTEXITCODE -ne 0) {
    throw "git status failed."
}
if (-not [string]::IsNullOrWhiteSpace(($dirtyStatus -join ""))) {
    throw "Working tree is not clean. Commit or stash changes before publishing a GitHub Release."
}

$assetArgs = $packagedZips.ToArray()
$notesFile = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), "vitalsurgery-release-notes-$version.md")
[System.IO.File]::WriteAllText($notesFile, $releaseNotesBody + "`n", [System.Text.UTF8Encoding]::new($false))
Push-Location $repoRoot
try {
    & gh release view $effectiveTag *> $null
    $releaseExists = ($LASTEXITCODE -eq 0)
    if ($releaseExists) {
        if (-not $Overwrite) {
            throw "GitHub Release '$effectiveTag' already exists. Pass -Overwrite to update it."
        }
        Write-Host "Updating existing GitHub Release '$effectiveTag'..."
        & gh release edit $effectiveTag --title "Vital Surgery $effectiveTag" --notes-file $notesFile
        if ($LASTEXITCODE -ne 0) { throw "gh release edit failed." }
        & gh release upload $effectiveTag @assetArgs --clobber
        if ($LASTEXITCODE -ne 0) { throw "gh release upload failed." }
    } else {
        Write-Host "Creating GitHub Release '$effectiveTag' with $($assetArgs.Count) archives..."
        & gh release create $effectiveTag @assetArgs --title "Vital Surgery $effectiveTag" --notes-file $notesFile
        if ($LASTEXITCODE -ne 0) { throw "gh release create failed." }
    }
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $notesFile) {
        Remove-Item -LiteralPath $notesFile -Force
    }
}
