# Validation only. Never write into a linked image. The canonical digest is
# over the first link, where resource 201 contains 64 ASCII zeroes.
function Get-Sf3LauncherTemplateHash([string]$Launcher,[string]$ClientDigest) {
    if($ClientDigest -notmatch '^[0-9a-fA-F]{64}$' -or $ClientDigest -eq ('0'*64)){throw 'Invalid client digest'}
    $data=[IO.File]::ReadAllBytes($Launcher)
    if($data.Length -gt 2MB){throw 'Unexpected launcher size'}
    $text=[Text.Encoding]::ASCII.GetString($data)
    $prefix='SF3NEXT-CLIENT-SHA256='
    $needle=$prefix+$ClientDigest.ToLowerInvariant()
    $index=$text.IndexOf($needle,[StringComparison]::Ordinal)
    if($index -lt 0 -or $text.LastIndexOf($needle,[StringComparison]::Ordinal) -ne $index){throw 'Launcher does not match the client'}
    [Text.Encoding]::ASCII.GetBytes(('0'*64)).CopyTo($data,$index+$prefix.Length)
    $sha=[Security.Cryptography.SHA256]::Create()
    try {return [BitConverter]::ToString($sha.ComputeHash($data)).Replace('-','').ToLowerInvariant()}
    finally {$sha.Dispose()}
}
