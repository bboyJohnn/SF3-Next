#requires -Version 7.4
# Rebuild the desktop client and native launcher using a local Windows release.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    [string]$Destination=(Join-Path $PSScriptRoot 'build')
)
$ErrorActionPreference='Stop'
$zip=(Get-Item -LiteralPath $Package).FullName
$dest=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if(Test-Path -LiteralPath $dest){throw 'Choose a new output directory. Never build over an installation.'}
$expected='560b3c5ac316c58e61b8a2cff61abfcd36eaa2775dafab4f6f06c976d7cd511e'

# Never run or load code from the input package. Reuse its resources and
# original third-party components, including all their license notices.
$inputFile=[IO.File]::OpenRead($zip)
try {
    if((Get-FileHash -InputStream $inputFile -Algorithm SHA256).Hash -ne $expected){
        throw 'Expected the unmodified SF3-Next-0.9.97-windows-x64.zip. Check its SHA-256.'
    }
    $inputFile.Position=0
    $archive=[IO.Compression.ZipArchive]::new($inputFile,[IO.Compression.ZipArchiveMode]::Read)
    try { [IO.Compression.ZipFileExtensions]::ExtractToDirectory($archive,$dest) }
    finally { $archive.Dispose() }
} finally { $inputFile.Dispose() }

$fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
if(!$vs){throw 'Install Visual Studio Build Tools with Roslyn and MSBuild.'}
$csc=Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
$base=@('/noconfig','/nostdlib+','/nologo','/langversion:latest','/platform:x64','/optimize+','/codepage:65001','/deterministic+','/warnaserror+')
$base+=@('mscorlib','System','System.Core')|ForEach-Object{"/r:$fx\$_.dll"}
$refs=@('System.IO.Compression','System.Web.Extensions','System.Drawing','System.Windows.Forms','System.Xml','System.Xaml','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\UIAutomationTypes','WPF\UIAutomationProvider')|ForEach-Object{"/r:$fx\$_.dll"}
$src=@('App','ClientDiagnostics','TournamentModels','TournamentCastBracket','TournamentDraw','TournamentBroadcast','TournamentArt','TournamentDemo','TournamentDemoSocial','TournamentRehearsal','TournamentPractice','TournamentPlayback','TournamentDirector','SpectatorOverlay','TournamentAlerts','TournamentViewerNotify','TournamentIcons','TournamentBracket','Tournaments','TournamentForm','TournamentDetails','TournamentLive','TournamentManage','TournamentProfile','TournamentTests','Palettes','Notices','ProfileKeys','GameSetup','ConnectionSamples','MatchHealth','AccountArchive','AccountWindow','Navigation','GamepadNav','Theme','TextPolicy','SystemCheck','GraphicsProbe','StartupDialog','ReleaseClient','UpdateInstall','RomCheck','HudOptions','MatchHud','NetworkLink','LobbyNetwork','Countries','Language','LanguagePanel','Controllers','PortraitArt','Personalize','Arcade','Emoji','Media','Session','Lobby','LobbyWire','LobbyTest','Tables','Spectator','Layout','Replays','ReplayPlayer','ReplayBridge','ReplayTakeoverInput','Series','Boards','Responsive','Ranks','Profile','PlayerCard','ProfileTest','CloudReplay','Spaces','GeneralChat','SpacesTest','Training','Social','SocialTest','Matchmaking','Invitation','MatchTest','EmulatorPanel','EmulatorOptions')|ForEach-Object{"$PSScriptRoot\$_.cs"}

function Export-Sf3Resources([string]$File, [string]$Work) {
    $stream=[IO.File]::OpenRead($File)
    try {
        $pe=[System.Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $metadata=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            $section=$pe.PEHeaders.CorHeader.ResourcesDirectory
            [byte[]]$data=[Linq.Enumerable]::ToArray($pe.GetSectionData($section.RelativeVirtualAddress).GetContent(0,$section.Size))
            $resources=[ordered]@{}
            foreach($handle in $metadata.ManifestResources){
                $resource=$metadata.GetManifestResource($handle)
                $name=$metadata.GetString($resource.Name)
                $offset=[int]$resource.Offset
                $length=[BitConverter]::ToInt32($data,$offset)
                # The resource name is a manifest identifier, never a path.
                $path=Join-Path $Work ("item-$($resources.Count).bin")
                $out=[IO.File]::Create($path)
                try { $out.Write($data,$offset+4,$length) } finally { $out.Dispose() }
                $resources.Add($name,$path)
            }
            return $resources
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
}

$work=Join-Path ([IO.Path]::GetTempPath()) ('sf3-client-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try {
    $resources=Export-Sf3Resources "$dest\system\client.exe" $work
    # A failed compile must not look like a successful build.
    Remove-Item -LiteralPath "$dest\system\client.exe","$dest\SF3-Next.exe"
    $icon=Join-Path $work 'SF3-Next.ico'
    Copy-Item -LiteralPath $resources['SF3-Next.ico'] -Destination $icon
    # Compile the real launcher with its RC file and matching release icon.
    $native=Join-Path $work 'bootstrap'
    [void][IO.Directory]::CreateDirectory($native)
    foreach($f in 'Start.cpp','Start.manifest','Start.rc','Build.ps1','Integrity.h'){
        Copy-Item -LiteralPath "$PSScriptRoot\bootstrap\$f" -Destination $native
    }
    . "$PSScriptRoot\Check-Launcher.ps1"
    if(!('Sf3BuildIdentity' -as [type])){Add-Type -Path "$PSScriptRoot\bootstrap\BuildIdentity.cs"}
    $linked=Join-Path $work 'link'
    $template=Join-Path $work 'template'
    [void][IO.Directory]::CreateDirectory($template)
    & "$native\Build.ps1" -Destination $linked
    [Sf3BuildIdentity]::Build($linked,$template,$true)
    $canonical=(Get-FileHash -LiteralPath "$template\SF3-Next.exe").Hash.ToLowerInvariant()
    $pins=foreach($bin in 'system/sf3-net.exe','emulator/sf3-fbneo.exe'){
        (Get-FileHash -LiteralPath "$dest\$bin").Hash.ToLowerInvariant()+'  '+$bin
    }
    $pins+=($canonical+'  launcher.template')
    [IO.File]::WriteAllLines($resources['update.hashes'],[string[]]$pins,[Text.Encoding]::ASCII)

    # Keep manifest order and the SF3-Next assembly name for WPF pack URIs.
    $pack=foreach($name in $resources.Keys){
        $path=$resources[$name]
        if($name -cmatch '^language\.([a-z]{2})$'){ $path="$PSScriptRoot\languages\$($Matches[1]).tsv" }
        if($name -ceq 'Main.xaml'){ $path=Join-Path $PSScriptRoot $name }
        "/resource:$path,$name"
    }
    & $csc @base @refs @pack '/target:winexe' "/win32icon:$icon" "/out:$dest\system\SF3-Next.exe" @src
    if($LASTEXITCODE){throw 'Client build failed.'}
    Move-Item -LiteralPath "$dest\system\SF3-Next.exe" -Destination "$dest\system\client.exe" -Force

    [Sf3BuildIdentity]::Build($linked,$dest,$false)
    $clientHash=(Get-FileHash -LiteralPath "$dest\system\client.exe").Hash
    $bound=Get-Sf3LauncherTemplateHash "$dest\SF3-Next.exe" $clientHash
    if($bound -cne $canonical){throw 'Launcher identity mismatch after completing the resource'}
    $manifest=Join-Path $dest 'SHA256SUMS.txt'
    $lines=foreach($line in [IO.File]::ReadAllLines($manifest)){
        $name=$line.Substring(66)
        (Get-FileHash -LiteralPath (Join-Path $dest $name)).Hash+'  '+$name
    }
    [IO.File]::WriteAllLines($manifest,[string[]]$lines,[Text.Encoding]::ASCII)
    "Built $dest\SF3-Next.exe"
} finally {
    # This directory was created above for this invocation only.
    foreach($folder in @((Join-Path $work 'bootstrap'),(Join-Path $work 'template'),(Join-Path $work 'link'),$work)){
        if([IO.Directory]::Exists($folder)){
            foreach($file in [IO.Directory]::GetFiles($folder)){[IO.File]::Delete($file)}
            [IO.Directory]::Delete($folder)
        }
    }
}
