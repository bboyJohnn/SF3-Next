param([Parameter(Mandatory=$true)][string]$Destination, [switch]$Tests)
$ErrorActionPreference='Stop'
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'Visual Studio C++ x86 tools are required for SF3-Next.exe.'}
$vcVersion=(Get-Content -LiteralPath "$vs\VC\Auxiliary\Build\Microsoft.VCToolsVersion.default.txt" -Raw).Trim()
$vc="$vs\VC\Tools\MSVC\$vcVersion"
$bin="$vc\bin\Hostx64\x86"
$sdk=Get-ItemPropertyValue 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' KitsRoot10
$version=Get-ChildItem -LiteralPath "$sdk\bin" -Directory | Where-Object {
    $_.Name -match '^10[.]\d+[.]\d+[.]\d+$' -and (Test-Path -LiteralPath "$($_.FullName)\x64\rc.exe") -and
    (Test-Path -LiteralPath "$sdk\Lib\$($_.Name)\um\x86\kernel32.lib")
} | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1 -ExpandProperty Name
if(!$version){throw 'Install a Windows SDK with the x86 libraries.'}
$dest=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
[void][IO.Directory]::CreateDirectory($dest)
# Keep compiler outputs out of the source tree and the release folder.
$work=Join-Path $env:TEMP ('sf3-bootstrap-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
Push-Location -LiteralPath $PSScriptRoot
try {
    # The actual build adds resource 201 after the managed assembly is ready.
    # The unit test contains only the SHA-256 of the three letters "abc".
    if(Test-Path -LiteralPath 'ClientPin.rc'){throw 'Unexpected generated resource in the source directory'}
    $pin=if($Tests){'201 RCDATA BEGIN "SF3NEXT-CLIENT-SHA256=ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" END'}else{''}
    [IO.File]::WriteAllText("$work\ClientPin.rc",($pin+[Environment]::NewLine),[Text.Encoding]::ASCII)
    & "$sdk\bin\$version\x64\rc.exe" /nologo /i "$work" /fo "$work\Start.res" Start.rc
    if($LASTEXITCODE){throw 'SF3-Next resources failed.'}
    $opts=@('/nologo','/std:c++17','/W4','/WX','/utf-8','/EHsc','/MT','/O1','/guard:cf','/GS','/X',
        "/I$vc\include","/I$sdk\Include\$version\ucrt","/I$sdk\Include\$version\shared","/I$sdk\Include\$version\um")
    $link=@('/link','/nologo','/MACHINE:X86','/MANIFEST:NO','/OPT:REF','/OPT:ICF','/DYNAMICBASE','/NXCOMPAT','/Brepro',
        "/LIBPATH:$vc\lib\x86","/LIBPATH:$sdk\Lib\$version\ucrt\x86","/LIBPATH:$sdk\Lib\$version\um\x86",
        'kernel32.lib','user32.lib','advapi32.lib','shell32.lib','comctl32.lib','bcrypt.lib')
    if(!$Tests){
        & "$bin\cl.exe" @opts "/Fo$work\Start.obj" "/Fe$dest\SF3-Next.exe" Start.cpp "$work\Start.res" @link /SUBSYSTEM:WINDOWS
        if($LASTEXITCODE){throw 'SF3-Next compilation failed.'}
    } else {
        & "$bin\cl.exe" @opts "/Fo$work\Tests.obj" "/Fe$dest\Check-Start.exe" Tests.cpp "$work\Start.res" @link /SUBSYSTEM:CONSOLE
        if($LASTEXITCODE){throw 'Startup checks did not compile.'}
        & "$dest\Check-Start.exe"
        if($LASTEXITCODE){throw 'Startup checks failed.'}
    }
} finally {
    Pop-Location
    foreach($name in 'ClientPin.rc','Start.res','Start.obj','Tests.obj'){
        $file=Join-Path $work $name
        if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}
    }
    Remove-Item -LiteralPath $work
}
