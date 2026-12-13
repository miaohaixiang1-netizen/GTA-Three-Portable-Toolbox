param([switch]$Apply, [string]$ProfilePath=(Join-Path $PSScriptRoot 'framegen-profile.txt'))
$ErrorActionPreference='Stop'
if ($Apply) {
    Remove-Item Env:LARP_XESS_FG,Env:LARP_XESS_PATH,Env:LARP_XEFG_ENGINE -ErrorAction SilentlyContinue
    
    if (!(Test-Path -LiteralPath $ProfilePath -PathType Leaf)) { return }
    $requested=([string](Get-Content -LiteralPath $ProfilePath -TotalCount 1)).Trim()
    if($requested -match '^lsfg(2|3|4)?$'){
        $bundle=Join-Path (Split-Path -Parent $PSScriptRoot) '统一工具箱源码\LosslessScaling\LosslessScaling.exe'
        if(!(Test-Path -LiteralPath $bundle -PathType Leaf)){return}
    }
    if($requested -match '^(dlss|fsr|mvfg|xefg)[3-6]$'){
        $language=Join-Path $PSScriptRoot 'toolbox-language.txt'
        if((Test-Path -LiteralPath $language -PathType Leaf) -and (Get-Content -LiteralPath $language -TotalCount 1).Trim() -eq 'en'){
            Write-Output "[Frame generation] Requested $requested. If unsupported, check the actual runtime status; the saved preset stays unchanged."
        }else{
            Write-Output "[插帧] 已请求 $requested。显卡或后端不支持该倍数时，以实际状态为准；所选预设不会被改写。"
        }
    }
    switch ($requested) {
        {$_ -match '^dlss[2-6]$'} {$env:LARP_UPSCALER='dlss';$env:LARP_FRAME_GENERATOR='dlss';$env:LARP_FRAME_GENERATION=$_.Substring(4)+'x'}
        {$_ -match '^fsr[2-4]$'} {$env:LARP_UPSCALER='fsr';$env:LARP_FRAME_GENERATOR='fsr';$env:LARP_FRAME_GENERATION=$_.Substring(3)+'x'}
        {$_ -match '^mvfg[2-6]$'} {$env:LARP_UPSCALER='fsr';$env:LARP_FRAME_GENERATOR='mvfg';$env:LARP_FRAME_GENERATION=$_.Substring(4)+'x'}
        {$_ -match '^streamline[2-4]$'} {
            $stream=Join-Path (Split-Path -Parent $PSScriptRoot) '统一工具箱源码\共享组件\Streamline'
            foreach($required in 'sl.interposer.dll','sl.common.dll','sl.dlss_g.dll','sl.reflex.dll','sl.pcl.dll','nvngx_dlssg.dll'){if(!(Test-Path -LiteralPath (Join-Path $stream $required) -PathType Leaf)){throw "Streamline 组件缺失：$required"}}
            $env:LARP_STREAMLINE_DIR=$stream;$env:LARP_FG_BACKEND='streamline';$env:LARP_FRAME_GENERATOR='dlss';$env:LARP_FRAME_GENERATION=$_.Substring(10)+'x'
        }
        'off' {$env:LARP_FRAME_GENERATION='off'}
        'lsfg' {$env:LARP_FRAME_GENERATION='off'}
        'lsfg2' {$env:LARP_FRAME_GENERATION='off'}
        'lsfg3' {$env:LARP_FRAME_GENERATION='off'}
        'lsfg4' {$env:LARP_FRAME_GENERATION='off'}
        {$_ -match "^xefg[234]$"} {
            $xess=Join-Path $PSScriptRoot 'bin\xess'
            $evidence=Join-Path $xess 'larp-xefg.sha256'
            $exe=Join-Path $PSScriptRoot 'bin\larp-xefg.exe'
            $base=Join-Path $PSScriptRoot 'bin\larp.exe'
            if(!(Test-Path -LiteralPath $base -PathType Leaf) -or (Get-FileHash -LiteralPath $base -Algorithm SHA256).Hash -ne '62D78FE11DD3AE0D8DA685DF95B7F5A0FDC28BA5F061DB7185BB47F948FA77AC'){throw '这份 XeSS 引擎仅与随包的 LARP 1.2.6-rc.1 配套。不改你保存的预设；请在工具箱切换插帧方式，或安装与新版引擎匹配的 XeSS 组件。'}
            if(!(Test-Path -LiteralPath $evidence -PathType Leaf) -or !(Test-Path -LiteralPath $exe -PathType Leaf) -or ([string](Get-Content -LiteralPath $evidence -TotalCount 1)).Trim() -ne (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash){
                throw 'XeSS FG backend missing or changed. Switch frame generation method or restore the XeSS component.'
            }
            $runtime=Join-Path $xess 'libxell.dll'
            if(!(Test-Path -LiteralPath $runtime -PathType Leaf) -or (Get-FileHash -LiteralPath $runtime -Algorithm SHA256).Hash -ne 'd2030dcd694fda8f2ec7e044b13e6db8f0b56d4ba9113a5efad334e3f3ded8c7'){throw 'XeSS runtime missing or failed integrity verification: libxell.dll'}
            $runtime=Join-Path $xess 'libxess_fg.dll'
            if(!(Test-Path -LiteralPath $runtime -PathType Leaf) -or (Get-FileHash -LiteralPath $runtime -Algorithm SHA256).Hash -ne 'ec5e0c65e075570c6ede72618bb666d0be0c2e10b2ea9762c0fe8cb8e375ab27'){throw 'XeSS runtime missing or failed integrity verification: libxess_fg.dll'}
            $env:LARP_UPSCALER='fsr'
            $env:LARP_FRAME_GENERATION='off'
            $env:LARP_FG_BACKEND='ngx'
            $env:LARP_MFG_UNLOCKER='0'
            $env:LARP_XESS_PATH=$xess
            $env:LARP_XESS_FG=$_.Substring(4)
            $env:LARP_XEFG_ENGINE=$exe
        }
        'default' {}
        default { Write-Warning '帧生成预设不认识；按 F10 的设置启动。' }
    }
    return
}
Write-Host 'LARP 内置帧生成：不安装额外组件，不修改驱动。'
Write-Host '1. DLSS 2 倍（需显卡和驱动支持）'
Write-Host '2. FSR 2 倍（DLSS 插帧不可用时可先试）'
Write-Host '3. MVFG 3 倍（实验档，搭配 FSR 超分）'
Write-Host '4. 关闭帧生成'
Write-Host '5. 取消启动预设，让 F10 设置接管'
Write-Host '6. 小黄鸭 LSFG（仅关闭内置插帧；小黄鸭从 Steam 单独启动）'
Write-Host '回车退出，不修改。'
$mode = switch (Read-Host '请选择') {
    '1' {'dlss2'} '2' {'fsr2'} '3' {'mvfg3'} '4' {'off'} '5' {'default'} '6' {'lsfg'} default {''}
}
if (!$mode) { return }
[IO.File]::WriteAllText($ProfilePath,$mode+[Environment]::NewLine,[Text.ASCIIEncoding]::new())
Write-Host '已保存，仅在下次启动时生效，不会自动启动游戏。'