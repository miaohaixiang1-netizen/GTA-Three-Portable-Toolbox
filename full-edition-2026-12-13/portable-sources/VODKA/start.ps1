param([switch]$Check,[switch]$Preheat,[switch]$NoTrainer,[switch]$NoFrameGen,[switch]$SeriesX,[switch]$Preload,[switch]$Prepare,[switch]$FrameGenCheck,[switch]$TrainerCheck,[switch]$NeuralRendering,[string]$Update)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$r=$PSScriptRoot
$exe=Join-Path $r 'vodka.exe'
$root=Split-Path -Parent $r
$shared=Join-Path $root '统一工具箱源码\共享组件'
$cfg=@{}
$profile=Join-Path $r 'vodka-profile.txt'
if(Test-Path -LiteralPath $profile){Get-Content -LiteralPath $profile -Encoding UTF8|ForEach-Object {
 if($_ -match '^([a-z]+)=([a-z0-9-]+)$'){$cfg[$Matches[1]]=$Matches[2]}
}}
$Preheat=$Preheat -or $Preload

function Get-VodkaTrainerSelection {
 $mode=if($cfg.trainer){[string]$cfg.trainer}else{'off'}
 if($mode -notin @('off','kerosene','ghost','luna')){throw '修改器配置无效，请在工具箱重新选择。'}
 $mods=Join-Path $r 'mods'
 $ghostDir=Join-Path $r 'trainer-ghost'
 $k=Join-Path $mods 'Kerosene.asi'
 if($Preheat){return [pscustomobject]@{Mode='off';Path=$mods}}
 if(Test-Path -LiteralPath (Join-Path $mods 'ghst-trainer.dll') -PathType Leaf){throw 'mods 里有手动安装的 Ghost，请先移出再开始，不会覆盖它。'}
 $luna=Join-Path $mods 'worldsmith.dll'
 if(Test-Path -LiteralPath $luna -PathType Leaf){
  if((Get-FileHash -LiteralPath $luna).Hash -ne 'EB4BE878B7ED207BDC55E015386AB8D63D0B73B183136AC492280B6B325E5A3A'){throw 'mods 中有其他 WorldSmith，请手动移出，工具箱不会覆盖。'}
  if($mode -ne 'luna'){throw 'LUNA 仍在 mods 中，请先在工具箱切换修改器。'}
 }
 if($mode -eq 'luna' -and !(Test-Path -LiteralPath $luna -PathType Leaf)){throw 'LUNA 缺失，请在工具箱重新选择。'}
 if($NoTrainer -and $mode -eq 'luna'){throw 'LUNA 已启用；请在工具箱关闭后再使用无修改器启动。'}
 if($NoTrainer){$mode='off'}
 if($mode -ne 'kerosene' -and (Test-Path -LiteralPath $k -PathType Leaf)){throw 'Kerosene 仍在 mods 中，请先用工具箱切换/停用，避免两个修改器同时加载。'}
 if($mode -eq 'kerosene'){
  $h=Join-Path $mods 'ViceHook.dll'
  if(!(Test-Path -LiteralPath $k -PathType Leaf) -or !(Test-Path -LiteralPath $h -PathType Leaf) -or
    (Get-FileHash -LiteralPath $k).Hash -ne 'F04C2167785F5DB2A87C5D74ABF32A1324BBD65EC05A0CA7735394CDB024FBDD' -or
    (Get-FileHash -LiteralPath $h).Hash -ne 'BECFED30AB81B0C15228C0E2239DA8719F4DDD421BAACF4A21E88857A420DD36'){throw 'Kerosene 或 ViceHook 缺失/校验失败，请在工具箱重新选择。'}
 }
 if($mode -eq 'ghost'){
  $dll=Join-Path $ghostDir 'ghst-trainer.dll'
  foreach($f in $ghostDir,$dll,(Join-Path $ghostDir 'ghst-trainer.ini')){
   if((Test-Path -LiteralPath $f) -and ((Get-Item -LiteralPath $f -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Ghost 目录含有链接，不加载。'}
  }
  if(!(Test-Path -LiteralPath $exe -PathType Leaf) -or (Get-FileHash -LiteralPath $exe).Hash -notin @('DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F')){throw '当前 VODKA 构建不在 Ghost 兼容清单，请选关闭再启动。'}
  if(!(Test-Path -LiteralPath $dll -PathType Leaf) -or (Get-FileHash -LiteralPath $dll).Hash -ne 'BCC004471FDA6267D0637E37CB1600F237808CF462C75833E12BA6BFAE8897A4'){throw 'Ghost 缺失或校验失败，请在工具箱重新选择。'}
  if(@(Get-ChildItem -LiteralPath $ghostDir -File -Force | Where-Object {$_.Extension -in '.dll','.asi' -and $_.Name -ne 'ghst-trainer.dll'}).Count){throw 'Ghost 目录有意外的 DLL/ASI，请先移出。'}
  $mods=$ghostDir
 }
 [pscustomobject]@{Mode=$mode;Path=$mods}
}
if($TrainerCheck){ Get-VodkaTrainerSelection | ConvertTo-Json -Compress; return }

$nrDll=$null; $nrIntensity=$null
if($NeuralRendering){
 if($Preheat -or $NoFrameGen){throw 'DLSS 5 独立启动不能用于离线预热或禁用插帧模式。'}
 if(!$env:LOCALAPPDATA){throw '找不到 Windows 本机组件目录。'}
 $nrDll=Join-Path $env:LOCALAPPDATA 'GTA-PortableToolbox\OpenNR\310.9.16-fp16\nvngx_dlssnr.dll'
 if(!(Test-Path -LiteralPath $nrDll -PathType Leaf) -or (Get-FileHash -LiteralPath $nrDll -Algorithm SHA256).Hash -ne 'CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED'){throw '请先在 VODKA 的 DLSS 5 画面增强中导入正确的 OpenNR 310.9.16 FP16 DLL。普通启动不受影响。'}
 $cfg.fg='mvfg4'
 if($cfg.nrstrength -match '^s([0-9]|[1-3][0-9]|40)$'){
   $nrIntensity=([decimal]$Matches[1]/20).ToString('0.00',[cultureinfo]::InvariantCulture)
 }
}
$mvfg=$cfg.fg -match '^mvfg([234])$'
if($mvfg){
 $mvfgMultiplier=$Matches[1]
 $variant=Join-Path $r $(if($NeuralRendering){'vodka-nr-mvfg.exe'}else{'vodka-mvfg.exe'})
 $expectedVariant=if($NeuralRendering){'DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F'}else{'DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F'}
 if(!(Test-Path -LiteralPath $variant -PathType Leaf) -or (Get-FileHash -LiteralPath $variant).Hash -ne $expectedVariant -or !(Test-Path -LiteralPath $exe -PathType Leaf) -or (Get-FileHash -LiteralPath $exe).Hash -ne 'DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F'){throw 'MVFG 只接入工具箱自带的 VODKA 0.7.0 中文版。主引擎或扩展不匹配，请在插帧页改选其他方式。'}
 $exe=$variant
}
function Set-PortableFrameGeneration {
 $env:LARP_FRAME_GENERATOR=$null
 $env:LARP_FRAME_GENERATION=$null
 $env:LARP_MFG_UNLOCKER=$null
 $env:LARP_XESS_FG=$null
 $env:LARP_XESS_PATH=Join-Path $r 'xess'
 if(!(Test-Path -LiteralPath $env:LARP_XESS_PATH -PathType Container)){$env:LARP_XESS_PATH=Join-Path $shared 'xess'}
 $pick=if($cfg.fg){$cfg.fg}else{'off'}
 $mode='game';$runtime='game'
 if($NoFrameGen -or $Preheat){$mode='off';$runtime='disabled-for-this-run'}
 elseif($mvfg){$env:LARP_FRAME_GENERATOR='mvfg';$env:LARP_XESS_FG='off';$mode=$mvfgMultiplier+'x';$runtime='mvfg-native'}
 elseif($pick -in @('dlss2','dlss3','dlss4')){
  $mode=$pick.Substring(4)+'x'
  $dir=Join-Path $shared 'Streamline'
  $required=@('sl.interposer.dll','sl.common.dll','sl.dlss_g.dll','sl.reflex.dll','sl.pcl.dll','nvngx_dlssg.dll')
  $missing=@($required | Where-Object {!(Test-Path -LiteralPath (Join-Path $dir $_) -PathType Leaf)})
  if($missing.Count -gt 0){
   $mode='off';$runtime='missing-streamline';Write-Warning ('VODKA：缺少 DLSS 插帧组件，本次不启用；保留预设。缺少：'+($missing -join ', '))
  }else{
   $env:LARP_FRAME_GENERATOR='dlss';$runtime='streamline'
   if($mode -in @('3x','4x')){
    $mfgHash='AE31D1D40AD47C017E7A61C94B40EE828475EBC544BF4A84711C70B7FA46DB7C'
    foreach($path in @((Join-Path $r 'mfg\MFGUnlocker.dll'),(Join-Path $shared 'mfg\MFGUnlocker.dll'),(Join-Path $shared 'mfg\winmm.dll'))){
     if((Test-Path -LiteralPath $path -PathType Leaf) -and ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $mfgHash)){
      $env:LARP_MFG_UNLOCKER=$path;$runtime='streamline+mfg';break
     }
    }
    if(!$env:LARP_MFG_UNLOCKER){Write-Warning 'VODKA：未找到与 0.4.15 发布清单一致的 MFG 组件；保留所选倍率，实际取决于显卡与驱动。'}
   }
  }
 }elseif($pick -match '^xess([234])$'){
  $mult=$Matches[1]
  $dir=$env:LARP_XESS_PATH
  $missing=@('libxess_fg.dll','libxell.dll' | Where-Object {!(Test-Path -LiteralPath (Join-Path $dir $_) -PathType Leaf)})
  if($missing.Count){
   $mode='off';$runtime='missing-xess';Write-Warning ('VODKA：缺少 XeSS 插帧库，本次不启用；保留预设。缺少：'+($missing -join ', '))
  }else{
   $env:LARP_FRAME_GENERATOR='xess';$env:LARP_XESS_FG=$mult;$mode=$mult+'x';$runtime='xess-native'
  }
 }elseif($pick -eq 'fsr2'){
  $dir=Join-Path $shared 'fsr'
  if((Test-Path -LiteralPath (Join-Path $dir 'amd_fidelityfx_loader_dx12.dll') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $dir 'amd_fidelityfx_framegeneration_dx12.dll') -PathType Leaf)){
   $env:LARP_FRAME_GENERATOR='fsr';$mode='2x';$runtime='fidelityfx'
  }else{$mode='off';$runtime='missing-fsr';Write-Warning 'VODKA：缺少 FSR 插帧组件，本次不启用；保留预设。'}
 }elseif($pick -match '^lsfg[234]$'){$mode='off';$runtime='external'}
 elseif($pick -ne 'game'){$mode='off';$runtime='off'}
 if($mode -ne 'game'){$env:LARP_FRAME_GENERATION=$mode}
 if($mvfg){
  $sr=if($cfg.sr -match '^xess-(quality|balanced|performance)$'){$Matches[1]}else{'balanced'}
  $lib=Join-Path $env:LARP_XESS_PATH 'libxess.dll'
  if(!(Test-Path -LiteralPath $lib -PathType Leaf) -or (Get-FileHash -LiteralPath $lib).Hash -ne '251659DD84A3E84DE67C886A4186E01F3ECA49B00641906FE38BB6B807E5D5B7'){throw 'MVFG + XeSS 超分组件缺失或校验失败。'}
  $env:LARP_UPSCALER='xess'
  $env:LARP_UPSCALER_SCALE=@{quality='0.667';balanced='0.58';performance='0.5'}[$sr]
 }
 [pscustomobject]@{requested=$pick;engine=$env:LARP_FRAME_GENERATOR;multiplier=$mode;runtime=$runtime;xess=$env:LARP_XESS_FG;upscaler=$env:LARP_UPSCALER;renderScale=$env:LARP_UPSCALER_SCALE;executable=(Split-Path -Leaf $exe);neuralRendering=[bool]$NeuralRendering;neuralIntensity=$nrIntensity}
}
if($FrameGenCheck){Set-PortableFrameGeneration | ConvertTo-Json -Compress;return}
function Set-ToolboxNeuralIntensity([string]$ini,[AllowNull()][string]$intensity){
 # A tagged suffix so user-authored values and comments can return unchanged.
 $nl=[Environment]::NewLine
 $begin='# GTA-TOOLBOX-NR-STRENGTH-BEGIN'
 $end='# GTA-TOOLBOX-NR-STRENGTH-END'
 $saved=''
 if(Test-Path -LiteralPath $ini -PathType Leaf){$saved=[IO.File]::ReadAllText($ini)}
 $pattern='(?m)(?:\r?\n){2}'+[regex]::Escape($begin)+'\r?\nintensity = [0-9.]+\r?\n'+[regex]::Escape($end)+'\r?\n?\z'
 $clean=[regex]::Replace($saved,$pattern,'')
 $target=$clean
 if($intensity){
   $target=$clean+$nl+$nl+$begin+$nl+'intensity = '+$intensity+$nl+$end+$nl
 }
 if($saved -eq $target){return}
 $parent=Split-Path -Parent $ini
 New-Item -ItemType Directory -Path $parent -Force|Out-Null
 $tmp=Join-Path $parent ('dlss5-'+[guid]::NewGuid().ToString('N')+'.tmp')
 try{
   [IO.File]::WriteAllText($tmp,$target,[Text.UTF8Encoding]::new($false))
   if(Test-Path -LiteralPath $ini){
    $rollback=$tmp+'.bak'
    [IO.File]::Replace($tmp,$ini,$rollback,$true)
    if(Test-Path -LiteralPath $rollback){Remove-Item -LiteralPath $rollback -Force}
   }else{[IO.File]::Move($tmp,$ini)}
 }finally{if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp -Force}}
}
function NeedCopy([string]$src,[string]$dst){
 if(!(Test-Path -LiteralPath $src -PathType Leaf)){throw "缺少共用组件：$src"}
 if(!(Test-Path -LiteralPath $dst -PathType Leaf)){
  New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force|Out-Null
  Copy-Item -LiteralPath $src -Destination $dst
 }
}
if($Update){throw '不支持单 EXE 升级。请使用带对应着色器和运行库的 VODKA 升级包。'}
$pm=Join-Path $r 'display-telemetry\PresentMon.exe'
$python=Join-Path $shared 'python\python.exe'
$pythonw=Join-Path $shared 'python\pythonw.exe'
if(!(Test-Path -LiteralPath $python -PathType Leaf) -or !(Test-Path -LiteralPath $pythonw -PathType Leaf)){
 $python=Join-Path $r 'runtime-python\python.exe'
 $pythonw=Join-Path $r 'runtime-python\pythonw.exe'
}
$radio=Join-Path $r 'RadioSub\radio.py'
$loop=Join-Path $r 'RadioSub\loopback.exe'
if(!(Test-Path -LiteralPath $loop -PathType Leaf)){
 foreach($group in @('LARP','MiniXS','Darner','DelusionFix','JAXE')){
  $src=Join-Path $root "$group\RadioSub\loopback.exe"
  if(Test-Path -LiteralPath $src -PathType Leaf){NeedCopy $src $loop;break}
 }
}
if($Prepare){
 if(!(Test-Path -LiteralPath "$r\D3D12\D3D12Core.dll" -PathType Leaf)){
   throw '请放入微软 D3D12 Agility SDK 1.620.2 的 D3D12Core.dll。'
 }
 Write-Output '运行库准备完成。DLSS / Streamline 复用工具箱的共享组件。'
 return
}
$game=(Get-Content -LiteralPath "$r\game-dir.txt" -Raw -Encoding UTF8).Trim()
$title=Join-Path $game 'game_scarlett_master.exe'
if(!(Test-Path -LiteralPath $title -PathType Leaf)){throw '游戏路径失效。'}
Get-ChildItem Env:|Where-Object Name -Match '^(LARP_|VICTORY_|MINIXS_)'|ForEach-Object {Remove-Item -LiteralPath "Env:$($_.Name)"}
$env:VODKA_NR_FORCE_NVIDIA=$null; $env:LARP_DLSS_NR='off'
if($NeuralRendering){
 $env:VODKA_NR_FORCE_NVIDIA='1'
 $env:LARP_DLSS_NR_PATH=$nrDll
 $env:LARP_DLSS_NR='on'
 Write-Output '[VODKA] DLSS 5 启动：F11 开关，Ctrl+F11 对比，F9 看状态。'
}
$env:LARP_GAME_DIR=$game
$env:LARP_CACHE_DIR=Join-Path $r $(if($mvfg){'cache-mvfg'}else{'cache'})
$env:LARP_DATA_DIR=Join-Path $r 'data'
$env:LARP_SHADER_REPLACE=Join-Path $r 'shader-replace'
$env:LARP_DLSS_PATH=Join-Path $shared 'dlss'
$env:LARP_STREAMLINE_DIR=Join-Path $shared 'Streamline'
$env:LARP_FSR_PATH=Join-Path $shared 'fsr'
$res=@{'native'=$null;'4k'='3840x2160';'1440p'='2560x1440';'1080p'='1920x1080';'900p'='1600x900';'720p'='1280x720'}
$env:LARP_RESOLUTION=if($cfg.ContainsKey('res') -and $res.ContainsKey($cfg.res)){$res[$cfg.res]}else{'2560x1440'}
$env:LARP_FRAME_RATE=if($cfg.fps -in @('30','40','60','120')){$cfg.fps}else{'30'}
switch($cfg.rt){'on'{$env:LARP_RT='hardware'} 'off'{$env:LARP_RT='off'}}
if($cfg.sr -match '^(dlss|fsr|xess)-(quality|balanced|performance)$'){
 $env:LARP_UPSCALER=$Matches[1];$env:LARP_UPSCALER_SCALE=@{quality='0.667';balanced='0.58';performance='0.5'}[$Matches[2]]
}elseif($cfg.sr -eq 'off'){$env:LARP_UPSCALER='off'}
$dlssOk=Test-Path -LiteralPath (Join-Path $env:LARP_DLSS_PATH 'nvngx_dlss.dll') -PathType Leaf
$fsrOk=Test-Path -LiteralPath (Join-Path $env:LARP_FSR_PATH 'amd_fidelityfx_loader_dx12.dll') -PathType Leaf
if(($env:LARP_UPSCALER -eq 'dlss' -and !$dlssOk) -or ($env:LARP_UPSCALER -eq 'fsr' -and !$fsrOk)){
 Write-Warning '此旧包未带所选超分组件，本次用游戏默认超分。';$env:LARP_UPSCALER=$null;$env:LARP_UPSCALER_SCALE=$null
}
$fgState=Set-PortableFrameGeneration
if($mvfg){Write-Output ("[VODKA SR] XeSS 超分，渲染比例 {0}，不会修改原保存预设。" -f $env:LARP_UPSCALER_SCALE)}
if($env:LARP_UPSCALER -eq 'xess' -and !(Test-Path -LiteralPath (Join-Path $env:LARP_XESS_PATH 'libxess.dll') -PathType Leaf)){
 Write-Warning '缺少 XeSS 超分库，本次用游戏默认超分。';$env:LARP_UPSCALER=$null;$env:LARP_UPSCALER_SCALE=$null
}
Write-Output ("[VODKA FG] 预设={0}；传入引擎={1} {2}；组件={3}。这是启动参数，不是实测帧率。" -f $fgState.requested,$fgState.engine,$fgState.multiplier,$fgState.runtime)
$env:LARP_DISPLAY_MODE='borderless'
$env:LARP_PERF_OVERLAY='0'
$env:NO_COLOR='1'
$env:LARP_LOG='info'
$env:VODKA_TOOLBOX_HUD='1'
$trainerState=Get-VodkaTrainerSelection
$env:LARP_MODS_DIR=$trainerState.Path
$env:VODKA_KEROSENE=$null
$env:VODKA_GHOST=$null
Remove-Item Env:WORLDSMITH_DATA_DIR -ErrorAction SilentlyContinue
if($trainerState.Mode -eq 'luna'){
 $env:WORLDSMITH_DATA_DIR=Join-Path $r 'trainer-settings\luna'
 Write-Output '[VODKA] 已选择 LUNA，游戏内按 F8；兼容性需实机验证。'
}
if($Preheat){$env:LARP_NO_MODS='1'}
if($trainerState.Mode -eq 'kerosene'){$env:VODKA_KEROSENE='1'}
if($trainerState.Mode -eq 'ghost'){$env:VODKA_GHOST='1';Write-Output '[VODKA] Ghost 已选择；游戏内按 F12。'}
$threads=[Math]::Min([Environment]::ProcessorCount,24)
$n=0
if([int]::TryParse([string]$cfg.threads,[ref]$n) -and $n -ge 1){$threads=[Math]::Min($threads,$n)}
Push-Location -LiteralPath $r
try{
 if($Check){
  & $exe config
  if($LASTEXITCODE){throw '引擎预检失败'}
  & $python -B $radio --assets-check
  if($LASTEXITCODE){Write-Warning '字幕四库尚未就绪；F1 提示仍可用。请在字幕页选目录。'}
  Write-Output "预检通过：插帧 $env:LARP_FRAME_GENERATION；离线预热上限 $threads 线程"
  return
 }
 if(Get-Process 'vodka','vodka-mvfg','vodka-nr-mvfg','MiniXS','larp','larp-172-worldsmith','darner','jaxe' -ErrorAction SilentlyContinue){throw '请先保存退出正在运行的游戏。不会替你关。'}
 if($NeuralRendering){
  $nrIni=Join-Path $env:LARP_DATA_DIR '7952987A\dlss5.ini'
  Set-ToolboxNeuralIntensity $nrIni $nrIntensity
  if($nrIntensity){Write-Output "[VODKA] DLSS 5 强度（工具箱）：$nrIntensity"}
 }
 $capture=$null
 $log=Join-Path $r 'launcher-logs'; New-Item -ItemType Directory -Force -Path $log|Out-Null
 $suffix=if($Preheat){'-preheat'}else{'-play'}
 $stamp=(Get-Date -Format yyyyMMdd-HHmmss-fff)+$suffix
 $err=Join-Path $log "$stamp.err.log"
 $stdout=Join-Path $log "$stamp.out.log"
 if($Preheat){
  Write-Host "离线预热：$threads 线程，预热结束后不自动开游戏。"
  $a=@('prepare-shaders',('"'+$game+'"'),'--pipelines','--jobs',[string]$threads)
 }else{
  $mode=if($SeriesX){'series-x'}else{'series-s'}
  $a=@('run',('"'+$title+'"'),'--execute','--console',$mode)
  Write-Host 'F1 快捷键 | F4 字幕 | F6 自用 HUD | F7 视角 | F9 原生性能 | F10 设置 | F12 修改器（开启时） | Shift+F2 字幕布局'
 }

 # QQ Music is opt-in and only loads with a known VODKA 0.7.0 executable.
 $env:QQ_RADIO_CAPTURE_HELPER=$null
 $env:VODKA_QQ_RADIO_STATE=$null
 $qqPlugin=Join-Path $r 'mods\qqradio.asi'
 $qqRoot=Join-Path $shared 'QQ.Radio'
 $qqActive=$false
 if(!$Preheat -and (Test-Path -LiteralPath $qqPlugin -PathType Leaf)){
  try{
   $hash=(Get-FileHash -LiteralPath $exe).Hash
   $known=@('DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F')
   $qqChecks=@(
    @($qqPlugin,'461C32D1A25DAB3C39AEFDBC466EE620EEAD423512A1C985F5F9CFF61C1BA9B6'),
    @($loop,'8536DF2B925750103011C2EE33FEEBF5DFFE727524BB8367F2C3FC7FA8072A21'),
    @((Join-Path $r 'mods\ViceHook.dll'),'BECFED30AB81B0C15228C0E2239DA8719F4DDD421BAACF4A21E88857A420DD36')
   )
   if($hash -notin $known){throw '当前引擎不是受支持的 VODKA 0.7.0'}
   foreach($c in $qqChecks){if(!(Test-Path -LiteralPath $c[0] -PathType Leaf) -or (Get-FileHash -LiteralPath $c[0]).Hash -ne $c[1]){throw "组件校验失败：$($c[0])"}}
   $env:QQ_RADIO_CAPTURE_HELPER=$loop
   $env:VODKA_QQ_RADIO_STATE=Join-Path $r 'mods\qqradio-state.json'
   $qqActive=$true
   Write-Host '[QQ 电台] 独立电台已开启。'
  }catch{Write-Warning "[QQ 电台] 本次跳过：$_"}
 }
 $p=Start-Process -FilePath $exe -ArgumentList $a -WorkingDirectory $r -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $err
 if(!$Preheat){
  Start-Process -FilePath $pythonw -ArgumentList @('-B',('"'+$radio+'"'),[string]$p.Id) -WorkingDirectory (Split-Path $radio) -WindowStyle Hidden

  $netEaseHelper=Join-Path (Split-Path -Parent $r) '统一工具箱源码\共享组件\NetEase.Radio\native-lyrics-companion.ps1'
  if(Test-Path -LiteralPath $netEaseHelper -PathType Leaf){
   . $netEaseHelper
   Start-NetEaseRadioLyrics -Project $r -Python $pythonw -GameId $p.Id
  }
  $qqLyricScript=Join-Path $qqRoot 'qq_native_follow.py'
  if($qqActive -and (Test-Path -LiteralPath $qqLyricScript -PathType Leaf) -and !(Test-Path -LiteralPath (Join-Path $r 'mods\qq-native-follow.disabled'))){
   try{Start-Process -FilePath $pythonw -ArgumentList @('-B',('"'+$qqLyricScript+'"'),[string]$p.Id,('"'+$r+'"')) -WorkingDirectory $r -WindowStyle Hidden|Out-Null}
   catch{Write-Warning '[QQ 电台] 歌词联动未启动，游戏不受影响。'}
  }


  $hudOpts=@('--exit-with-game');if($cfg.hud -eq 'on'){$hudOpts+='--show-on-start'}
  Start-Process -FilePath $python -ArgumentList (@('-B',('"'+(Join-Path $r 'hud.py')+'"'),('"'+$err+'"'),[string]$p.Id)+$hudOpts) -WorkingDirectory $r -WindowStyle Hidden -RedirectStandardError "$log\hud-$($p.Id).err.txt" -RedirectStandardOutput "$log\hud-$($p.Id).out.txt"
 }
 if(!$Preheat -and !$NoFrameGen){
  $pm=Join-Path $r 'display-telemetry\PresentMon.exe'
  if(Test-Path -LiteralPath $pm -PathType Leaf){
   try{
    $csv=Join-Path $log "live-display-stream-$($p.Id).csv"
    $capture=Start-Process -FilePath $pm -ArgumentList @('--process_id',[string]$p.Id,'--session_name',"VODKA-$($p.Id)",'--v1_metrics','--no_track_gpu','--no_track_input','--no_console_stats','--exclude_dropped','--terminate_on_proc_exit','--output_file',('"'+$csv+'"')) -WorkingDirectory $r -WindowStyle Hidden -PassThru -RedirectStandardError "$csv.err" -RedirectStandardOutput "$csv.out"
   }catch{ Write-Warning '无法开启显示帧率采集；可用 F9 查看引擎统计。' }
  }
 }
 try{$p.WaitForExit()}finally{
  if($capture -and !$capture.HasExited -and !$capture.WaitForExit(3000)){ $capture.Kill() }
 }
 if($p.ExitCode){Get-Content -LiteralPath $err -Tail 24;throw "VODKA 退出码 $($p.ExitCode)；日志 $err"}
 Write-Host "完成。日志：$err"
}finally{Pop-Location}
