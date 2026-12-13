# Capability check only; default launch never sources this file.
function Assert-OfficialNeuralRendering([ValidateSet('L','D')][string]$edition,[string]$bin,[string]$dlss){
    foreach($n in 'larp','larp-xefg','larp-trainer','larp-coop-local','larp-dlssnr-official','larp-df-dlssnr-official','vodka','vodka-mvfg','vodka-nr-mvfg','jaxe','game_scarlett_master','LosslessScaling'){
        if(Get-Process -Name $n -ErrorAction SilentlyContinue){throw '请先退出正在运行的游戏、预热或外部插帧。'}
    }
    $base=if($edition -eq 'L'){'8E0461E4868939D031B71E47AA9490D1A5B1C22535F41941280DB9664EA2DA96'}else{'301D2F3836784C063C063F73ABE71F440BE1D6E739A86EACA51F3E6121A8440F'}
    $name=if($edition -eq 'L'){'larp-dlssnr-official.exe'}else{'larp-df-dlssnr-official.exe'}
    $sha=if($edition -eq 'L'){'E3A4F0FC5C365290F4EF3A101674FE21C85635B8CC42B8A32606E7F5F3A1BE2C'}else{'F2D7F3901076EEA986FB9CE41F504B55885E7C804EB705BB3289D240F8DD7042'}
    $normal=Join-Path $bin 'larp.exe'
    $sidecar=Join-Path $bin $name
    if(!(Test-Path -LiteralPath $normal -PathType Leaf) -or (Get-FileHash -LiteralPath $normal).Hash -ne $base){throw '官方 DLSS 5 扩展与当前主程序版本不匹配，普通启动不受影响。'}
    if(!(Test-Path -LiteralPath $sidecar -PathType Leaf) -or (Get-FileHash -LiteralPath $sidecar).Hash -ne $sha){throw '官方 DLSS 5 扩展缺失或校验失败，请完整解压当前便携版。'}
    if(!(Test-Path -LiteralPath (Join-Path $bin 'D3D12\D3D12Core.dll') -PathType Leaf)){throw 'D3D12 运行库未就绪，请先使用对应组的运行库修复入口。'}
    $oldDlss=$env:LARP_DLSS_PATH
    $oldProbe=$env:LARP_DF_NR_PROBE
    $oldNr=$env:LARP_DLSS_NR
    $oldError=$ErrorActionPreference
    Push-Location -LiteralPath (Split-Path -Parent $bin)
    try{
       $ErrorActionPreference='Continue'
       $env:LARP_DLSS_PATH=$dlss
       $env:LARP_DF_NR_PROBE='1'
       $env:LARP_DLSS_NR='1'
       $command=if($edition -eq 'L'){'probe-nr'}else{'hardware'}
       $captured=(& $sidecar $command 2>&1 | ForEach-Object {$_.ToString()}) -join [Environment]::NewLine
       $ec=$LASTEXITCODE
    } finally {
       $ErrorActionPreference=$oldError
       $env:LARP_DLSS_PATH=$oldDlss
       $env:LARP_DF_NR_PROBE=$oldProbe
       $env:LARP_DLSS_NR=$oldNr
       Pop-Location
    }
    $answers=($captured -split '\r?\n')|Where-Object {$_ -match '^(gpu\s+|gpu\.name\s*=|neural rendering:|gpu\.dlss_nr_official\s*=)'}
    foreach($x in $answers){Write-Host "[DLSS 5] $x"}
    $gpuOk=$captured -match '(?im)^(?:gpu\s+|gpu\.name\s*=\s*)NVIDIA[^\r\n]*RTX 50[0-9]{2}(?=\D|$)'
    if(!$gpuOk -or $ec -ne 0){throw '需要 NVIDIA RTX 50 系及兼容官方运行时。当前显卡/驱动探测未通过；没有启动游戏。'}
    $available=if($edition -eq 'L'){$captured -match '(?im)^neural rendering:\s*advertised by official driver NGX \(no feature created\)\s*$'}else{$captured -match '(?im)^gpu\.dlss_nr_official\s*=\s*true\s*$'}
    if(!$available){throw '此 RTX 50 系显卡当前驱动未报告官方 DLSS 5 神经渲染支持；没有启动游戏。'}
    return $sidecar
}