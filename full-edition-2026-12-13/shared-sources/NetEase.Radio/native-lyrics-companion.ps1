
function Start-NetEaseRadioLyrics {
    param([string]$Project,[string]$Python,[int]$GameId)
    $mods = Join-Path $Project 'mods'
    if ($env:LARP_NO_MODS -eq '1' -or $env:JAXE_NO_MODS -eq '1') { return }
    if (!(Test-Path -LiteralPath (Join-Path $mods 'vi_radio.asi') -PathType Leaf)) { return }
    if ((Test-Path -LiteralPath (Join-Path $mods 'netease-native-follow.disabled')) -or
        (Test-Path -LiteralPath (Join-Path $Project 'RadioSub\netease-native-follow.disabled'))) {
        if ((Split-Path -Leaf $Project) -ne 'VODKA') { return }
    }
    $s = Join-Path $PSScriptRoot 'netease_native_follow.py'
    if (!(Test-Path -LiteralPath $s -PathType Leaf) -or !(Test-Path -LiteralPath $Python -PathType Leaf)) { return }
    try {
        Start-Process -FilePath $Python -ArgumentList @('-B',('"'+$s+'"'),[string]$GameId,('"'+$Project+'"')) -WorkingDirectory $Project -WindowStyle Hidden | Out-Null
    } catch { Write-Warning 'NetEase native lyrics could not start; game and existing captions are unaffected.' }
}
