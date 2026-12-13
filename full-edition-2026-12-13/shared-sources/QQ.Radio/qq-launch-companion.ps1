function Enable-ToolboxQQRadio {
 param([string]$Project,[string]$Engine,[string]$Loopback)
 $env:QQ_RADIO_CAPTURE_HELPER=$null
 $env:VODKA_QQ_RADIO_STATE=$null
 if($env:LARP_NO_MODS -eq '1' -or $env:JAXE_NO_MODS -eq '1'){return $false}
 $mod=Join-Path $Project 'mods\qqradio.asi'
 if(!(Test-Path -LiteralPath $mod -PathType Leaf)){return $false}
 $edition=Split-Path -Leaf $Project
 $hashes=@{
  'LARP'=@('8E0461E4868939D031B71E47AA9490D1A5B1C22535F41941280DB9664EA2DA96','77144989966A22D6B3A6F0644C46589B42D92A03DEB7018B852A41B1825651E5','E3A4F0FC5C365290F4EF3A101674FE21C85635B8CC42B8A32606E7F5F3A1BE2C')
  'Delusion-2.0'=@('B050304DEEE71E1D57F4A9F1D762596E3D45FA2DB71BE3934F4D90F98FD6AEB6')
  'JAXE'=@('FF4C1C6741747C794B32D2AA4AB551F59467D766BEE9C34AF754DB5337B1D233')
 }
 try {
  if(!$hashes.ContainsKey($edition) -or (Get-FileHash -LiteralPath $Engine).Hash -notin $hashes[$edition]){throw '引擎版本不在本包适配范围'}
  $hook=Join-Path $Project 'mods\ViceHook.dll'
  $guards=@(@($mod,'461C32D1A25DAB3C39AEFDBC466EE620EEAD423512A1C985F5F9CFF61C1BA9B6'),@($hook,'BECFED30AB81B0C15228C0E2239DA8719F4DDD421BAACF4A21E88857A420DD36'),@($Loopback,'8536DF2B925750103011C2EE33FEEBF5DFFE727524BB8367F2C3FC7FA8072A21'))
  foreach($tuple in $guards){
   if(!(Test-Path -LiteralPath $tuple[0] -PathType Leaf) -or (Get-FileHash -LiteralPath $tuple[0]).Hash -ne $tuple[1]){throw 'QQ 电台组件校验失败'}
  }
  $env:QQ_RADIO_CAPTURE_HELPER=$Loopback
  $env:VODKA_QQ_RADIO_STATE=Join-Path $Project 'mods\qqradio-state.json'
  Write-Host '[QQ 电台] 已将独立电台交给本次游戏加载。'
  return $true
 } catch {
  Write-Warning "[QQ 电台] 本次跳过：$_"
  return $false
 }
}
function Start-ToolboxQQLyrics {
 param([string]$Project,[string]$Python,[int]$GameId)
 if(Test-Path -LiteralPath (Join-Path $Project 'mods\qq-native-follow.disabled')){return}
 $s=Join-Path $PSScriptRoot 'qq_native_follow.py'
 if((Test-Path -LiteralPath $s -PathType Leaf) -and (Test-Path -LiteralPath $Python -PathType Leaf)){
  try {Start-Process -FilePath $Python -ArgumentList @('-B',('"'+$s+'"'),[string]$GameId,('"'+$Project+'"')) -WorkingDirectory $Project -WindowStyle Hidden | Out-Null}
  catch{Write-Warning '[QQ 电台] 歌词联动未启动；游戏不受影响。'}
 }
}