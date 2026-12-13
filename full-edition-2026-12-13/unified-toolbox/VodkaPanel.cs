using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class VodkaPanel:Form {
 readonly string dir, root, shared;
 readonly TextBox log=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
 readonly List<Button> operations=new List<Button>();
 readonly Dictionary<string,string> cfg=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 OwnedGameJob job;
 internal bool Working{get;private set;}
 internal Func<bool> OtherBusy;
 bool en;
 string T(string a,string b){return en?b:a;}
 string F(string p){return Path.Combine(dir,p);}
 string P(string p){var f=Path.Combine(shared,p);return p==@"python\python.exe"&&!File.Exists(f)?F(@"runtime-python\python.exe"):f;}
 static string Q(string p){return "\""+p.Replace("\"","\\\"")+"\"";}
 void Say(string s){if(!IsDisposed)log.AppendText(s+Environment.NewLine);}
 void Post(string s){if(s==null||IsDisposed||!IsHandleCreated)return;try{BeginInvoke((Action)(()=>Say(s)));}catch(InvalidOperationException){}}
 internal VodkaPanel(string path,bool? english=null){
   dir=path;root=Path.GetDirectoryName(path);shared=Path.Combine(root,@"统一工具箱源码\共享组件");
   if(File.Exists(F("vodka-profile.txt")))foreach(var line in File.ReadAllLines(F("vodka-profile.txt"))){var s=line.Split(new[]{'='},2);if(s.Length==2)cfg[s[0]]=s[1];}
   en=english??(Val("language","zh-CN")=="en"); Font=new Font("Microsoft YaHei UI",10);
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(24,12,24,12)};
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,96));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,24));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,130));Controls.Add(layout);
   var accent=Color.FromArgb(123,53,77);var ink=Color.FromArgb(29,44,60);var muted=Color.FromArgb(77,96,112);
   var hero=new TableLayoutPanel{Name="VodkaHero",Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8),ColumnCount=2,RowCount=3};
   hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));hero.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,166));
   foreach(int h in new[]{19,41,23})hero.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   hero.Controls.Add(Heading("VODKA / WINDOWS",accent,9,true),0,0);
   hero.Controls.Add(Heading(T("工具包","Toolbox"),ink,24,true),0,1);
   hero.Controls.Add(Heading(T("从启动游戏到迁移存档，一个窗口就够了。","Start the game or move saves and settings from one window."),muted,9,false),0,2);
   var badge=Heading(T("WINDOWS · 便携版","WINDOWS · PORTABLE"),accent,9,true);
   badge.Name="VodkaBadge";badge.BackColor=Color.FromArgb(242,224,232);badge.TextAlign=ContentAlignment.MiddleCenter;badge.Margin=new Padding(10,6,0,5);hero.Controls.Add(badge,1,1);
   var lang=B(en?"简体中文":"English",()=>{Write("language",en?"zh-CN":"en");var hub=FindFormHub();if(hub!=null)hub.ReloadVodka(!en);});
   lang.Name="VodkaLanguage";lang.Dock=DockStyle.Fill;lang.Margin=new Padding(10,1,0,0);lang.Font=new Font(Font.FontFamily,8);
   lang.ForeColor=accent;lang.BackColor=Color.White;lang.FlatStyle=FlatStyle.Flat;lang.FlatAppearance.BorderColor=Color.FromArgb(150,120,135);lang.TextAlign=ContentAlignment.MiddleCenter;
   hero.Controls.Add(lang,1,2);layout.Controls.Add(hero,0,0);
   var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1};layout.Controls.Add(grid,0,1);
   int row=0;
   Page(grid,ref row,T("01   基础设置","01   ESSENTIALS"),true,
      B(T("设置游戏目录","Set game folder"),GameFolder), B(T("离线预热","Offline preload"),()=>Start(false,true)),
      B(T("预热线程数","Preload threads"),()=>Choose("threads",T("预热线程数","Preload threads"),new[]{"max"}.Concat(Enumerable.Range(1,Environment.ProcessorCount).Select(n=>n.ToString())).ToArray(),"max")),
      B(T("检查运行库","Check runtime"),()=>Power("start.ps1",false,"-Check")),
      B(T("检查 D3D12 运行库","Check D3D12 runtime"),()=>Power("start.ps1",false,"-Prepare")),
      B(T("停止当前会话","Stop this session"),()=>{if(job!=null&&MessageBox.Show(this,T("强制停止可能丢失未保存进度。继续？","Force stop may lose unsaved progress. Continue?"),"VODKA",MessageBoxButtons.YesNo)==DialogResult.Yes)job.Dispose();}));
   var neural=B(T("DLSS 5 画面增强","DLSS 5 Neural Rendering"),NeuralSettings);
   neural.Name="VodkaNeuralRendering";
   var p033=B(T("打开 033 插帧窗口","Open 033 frame-gen window"),()=>{var h=FindFormHub();if(h!=null)h.Open033(en);});p033.Name="Open033Window";
   var openLS=B(T("打开内置小黄鸭","Open bundled Lossless Scaling"),()=>{
      var exe=SharedAddon.BundledLosslessExe(dir);
      if(!SharedAddon.BundledLosslessRunning(exe))SharedAddon.LaunchBundledLossless(exe,false);
      else Say(T("内置小黄鸭已在运行。","Bundled Lossless Scaling is running."));
   });
   openLS.Name="OpenBundledLossless";
   var editBindings=B(T("自定义键鼠","Customize keyboard / mouse"),()=>VodkaBindings.Show(TopLevelControl??this,F("bindings.ini"),en,CheckBindingsIdle,Say));
   editBindings.Name="VodkaCustomBindings";
   Page(grid,ref row,T("02   控制、画面与插帧","02   INPUT / DISPLAY / FG"),false,
      editBindings,
      B(T("F6 HUD 启动时显示","F6 HUD startup visibility"),()=>Choose("hud","HUD",new[]{"off","on"},"off")),
      B(T("输出分辨率","Output resolution"),()=>Choose("res",T("输出分辨率","Resolution"),new[]{"native","4k","1440p","1080p","900p","720p"},"1440p")),
      B(T("帧率上限","Base FPS cap"),()=>Choose("fps",T("基础帧率上限","Base FPS"),new[]{"30","40","60","120"},"30")),
      B(T("光追","Ray tracing"),()=>Choose("rt",T("光线追踪","Ray tracing"),new[]{"game","on","off"},"game")),
      B(T("超分设置","Super resolution"),SR),neural,
      B(T("插帧方式与倍数","Frame generation"),FG), openLS,
      p033,BundlePrune.ButtonFor(4,en),BundlePrune.ButtonFor(5,en),
      B(T("着色器堆说明","Shader heap information"),()=>Say(T("不自动写入显卡驱动配置。","Driver settings are not changed automatically."))));
   var radio=B(T("网易云电台 MOD\n启用 / 关闭","NetEase Radio mod\nEnable / disable"),NetEaseRadioSettings);
   radio.Name="VodkaNetEaseRadio";
   var qq=B(T("QQ 音乐电台 MOD\n启用 / 关闭","QQ Music radio mod\nEnable / disable"),()=>{CheckStopped();QQRadioSettings.Show(this,dir,en,Say);});qq.Name="VodkaQQRadio";
   Page(grid,ref row,T("03   修改器与 MOD","03   TRAINER & MODS"),false,
      B(T("修改器\nGhost / Kerosene / LUNA","Trainer\nGhost / Kerosene / LUNA"),KeroseneSettings),
      B(T("豪华版 DLC 补丁\n启用 / 关闭","Ultimate DLC patch\nEnable / disable"),()=>TogglePatch("ultimate_dlc_unlock.dll","豪华版 DLC","59D2B44243967EB9593E6FE659A7245FED37DA9BE99D23218AC8C10148A55AC9")),
      radio, qq, B(T("打开原生 MOD 目录","Open native mods folder"),()=>{Directory.CreateDirectory(F("mods"));Open(F("mods"));}));
   Page(grid,ref row,T("04   存档与字幕","04   SAVES & SUBTITLES"),false,
      B(T("导出迁移包","Export migration ZIP"),Export),
      B(T("导入或拖入迁移包","Import or drop migration ZIP"),()=>PickAndDrop("ZIP|*.zip",Import),Import),
      B(T("字幕显示设置","Caption layout"),()=>Power(@"RadioSub\caption_settings.ps1",false,"")),
      B(T("字幕来源","Subtitle source"),()=>Open("https://github.com/liusihang/Veyra-LocalizationPlus/releases")));
   var zipUpdate=B(T("升级 VODKA · 拖入完整 ZIP","Update VODKA · drop full ZIP"),()=>PickAndDrop("VODKA ZIP|*.zip",UpdateZip),UpdateZip);
   zipUpdate.Name="VodkaUpgradeZip";
   zipUpdate.DragEnter+=(sender,e)=>e.Effect=(!Working&&IsZipDrop(e.Data))?DragDropEffects.Copy:DragDropEffects.None;
   Page(grid,ref row,T("05   文件管理与更新","05   FILES & UPDATES"),false,
      zipUpdate,CacheMaintenance.Make(this,dir,"VODKA",en,Say),
      B(T("打开日志目录","Open logs"),()=>{Directory.CreateDirectory(F("launcher-logs"));Open(F("launcher-logs"));}),
      B(T("VODKA 项目目录","Open VODKA folder"),()=>Open(dir)),BundlePrune.ButtonFor(7,en));
   Page(grid,ref row,T("06   联机测试","06   CO-OP"),false,
      B(T("VODKA 发布页","VODKA releases"),()=>Open("https://github.com/skuza-oss/vodka/releases")),
      B(T("联机兼容情况","Co-op compatibility"),()=>Say(T("未验证 VODKA 的联机协议，不混用 LARP 联机 EXE。","VODKA co-op is unverified. Do not substitute LARP's co-op executable."))),
      B(T("使用说明","Guide"),Guide));
   layout.Controls.Add(Heading(T("操作记录","Operation log"),ink,9,true),0,2);layout.Controls.Add(log,0,3);
   Say(T("VODKA · 独立配置、管线和存档。","VODKA · isolated settings, pipelines and saves."));
 }
 UnifiedHub FindFormHub(){for(Control p=Parent;p!=null;p=p.Parent){var h=p as UnifiedHub;if(h!=null)return h;}return null;}
 void Page(TableLayoutPanel g,ref int row,string title,bool first,params Button[] b){CategoryList.Add(g,ref row,title,b,Font,first);CategoryList.EnablePageScroll(this);}
 Label Heading(string value,Color color,int size,bool bold){return new Label{Text=value,ForeColor=color,Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular),Dock=DockStyle.Fill,Margin=Padding.Empty,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};}
 internal bool VerifyLayout(){
   if(Controls.OfType<Control>().Any(c=>c.Name=="WeatherFixToggle")||!CategoryList.HasUniquePageButton(this,1,"VodkaCustomBindings")||!VodkaBindings.Verify())return false;
   var titles=CategoryList.Titles(this);
   var zip=Controls.Find("VodkaUpgradeZip",true).OfType<Button>().SingleOrDefault();
   if(Controls.Find("VodkaNeuralRendering",true).Length!=1||!VerifySrDialog()||!VerifyFrameDialog(false,false)||!VerifyFrameDialog(true,true)||!VerifyFrameDialog(false,true)||!VerifyFrameDialog(true,false)||zip==null||!zip.AllowDrop||!IsZipDrop(new DataObject(DataFormats.FileDrop,new[]{@"C:\任意名称.ZIP"}))||IsZipDrop(new DataObject(DataFormats.FileDrop,new[]{@"C:\vodka.exe"})))return false;
   return Controls.Find("VodkaQQRadio",true).OfType<Button>().Count()==1&&Controls.Find("VodkaNetEaseRadio",true).OfType<Button>().Count()==1&&Controls.Find("VodkaHero",true).Length==1&&Controls.Find("VodkaBadge",true).Length==1&&
       Controls.Find("VodkaLanguage",true).OfType<Button>().Single().Text==(en?"简体中文":"English")&&
       titles.SequenceEqual(en?new[]{"01   ESSENTIALS","02   INPUT / DISPLAY / FG","03   TRAINER & MODS","04   SAVES & SUBTITLES","05   FILES & UPDATES","06   CO-OP"}:
        new[]{"01   基础设置","02   控制、画面与插帧","03   修改器与 MOD","04   存档与字幕","05   文件管理与更新","06   联机测试"});
 }
 Button B(string label,Action a,Action<string> drop=null){
   var b=new Button{Text=label,TextAlign=ContentAlignment.MiddleLeft};
   b.Click+=(s,e)=>Try(a);
   if(drop!=null){b.AllowDrop=true;b.DragEnter+=(s,e)=>{e.Effect=!Working&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;};
    b.DragDrop+=(s,e)=>Try(()=>{var paths=(string[])e.Data.GetData(DataFormats.FileDrop);if(paths.Length!=1)throw new IOException("请选择一个文件。");drop(paths[0]);});}
   operations.Add(b);return b;
 }
 void Try(Action a){try{a();}catch(Exception x){Say(x.Message);MessageBox.Show(this,x.Message,"VODKA",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
 void Idle(){if(Working||(OtherBusy!=null&&OtherBusy()))throw new IOException(T("请结束游戏或维护任务后再试。","Finish running games and maintenance first."));}
 string Val(string key,string fallback){string s;return cfg.TryGetValue(key,out s)?s:fallback;}
 void Write(string key,string value){
   Idle();cfg[key]=value;var f=F("vodka-profile.txt");var tmp=f+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{File.WriteAllLines(tmp,cfg.Select(x=>x.Key+"="+x.Value),new UTF8Encoding(false));if(File.Exists(f))File.Replace(tmp,f,null);else File.Move(tmp,f);}finally{if(File.Exists(tmp))File.Delete(tmp);}
   Say(key+" = "+value);
 }
 static string HashFile(string path){using(var h=System.Security.Cryptography.SHA256.Create())using(var f=File.OpenRead(path))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","");}
 void CheckBindingsIdle(){
   Idle();
   var running=Process.GetProcessesByName("vodka").Concat(Process.GetProcessesByName("vodka-mvfg")).Concat(Process.GetProcessesByName("vodka-nr-mvfg")).ToArray();
   try{
     foreach(var p in running){
       string exe;
       try{exe=p.MainModule.FileName;}catch(InvalidOperationException){continue;}
       if(string.Equals(Path.GetDirectoryName(exe),dir,StringComparison.OrdinalIgnoreCase))throw new IOException(T("请先退出这份工具包的 VODKA。","Close this toolbox's VODKA first."));
     }
   }finally{foreach(var p in running)p.Dispose();}
 }
 void CheckStopped(){Idle();var running=Process.GetProcessesByName("vodka").Concat(Process.GetProcessesByName("vodka-mvfg")).Concat(Process.GetProcessesByName("vodka-nr-mvfg")).ToArray();try{if(running.Length>0)throw new IOException(T("请先退出 VODKA。","Close VODKA first."));}finally{foreach(var p in running)p.Dispose();}}
 void TogglePatch(string name,string label,string expected){
   CheckStopped();string src=F(Path.Combine("组件",name)),dst=F(Path.Combine("mods",name));
   if(!File.Exists(src)||HashFile(src)!=expected)throw new IOException(T("组件缺失或校验失败：","Component missing or failed verification: ")+name);
   bool active=File.Exists(dst);if(active&&HashFile(dst)!=expected)throw new IOException(T("同名文件版本不同，未作修改：","Different existing file; no changes made: ")+dst);
   var a=MessageBox.Show(this,label+T(" 当前："," currently ")+(active?T("开启","on"):T("关闭","off"))+T("。\n是：启用；否：关闭；取消：保持原样。下次启动生效。",".\nYes: enable; No: disable; Cancel: leave unchanged. Applies next launch."),label,MessageBoxButtons.YesNoCancel,MessageBoxIcon.Information);
   if(a==DialogResult.Cancel)return;if(a==DialogResult.Yes&&!active){Directory.CreateDirectory(Path.GetDirectoryName(dst));File.Copy(src,dst,false);}else if(a==DialogResult.No&&active)File.Delete(dst);
   Say(label+(a==DialogResult.Yes?T("已启用。"," enabled."):T("已关闭。"," disabled.")));
 }
 static void CopyMissingTree(string source,string target){
   if(!Directory.Exists(source))throw new IOException("Kerosene assets missing: "+source);Directory.CreateDirectory(target);
   foreach(string file in Directory.GetFiles(source)){string dest=Path.Combine(target,Path.GetFileName(file));if(!File.Exists(dest))File.Copy(file,dest,false);}
   foreach(string folder in Directory.GetDirectories(source))CopyMissingTree(folder,Path.Combine(target,Path.GetFileName(folder)));
 }
 void NetEaseRadioSettings(){
   CheckStopped();
   NetEaseRadio.ShowSettings(this,dir,en,Say);
 }

 void KeroseneSettings(){
   CheckStopped();
   string[] modes={"off","kerosene","ghost","luna"};
   using(var dialog=new Form{Text=T("修改器","Trainer"),ClientSize=new Size(470,185),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,Font=Font,MaximizeBox=false,MinimizeBox=false}){
    var choice=new ComboBox{Left=18,Top=18,Width=430,DropDownStyle=ComboBoxStyle.DropDownList};
    choice.Items.AddRange(new object[]{T("关闭","Off"),"Kerosene","Ghost","LUNA 露娜"});
    choice.SelectedIndex=Math.Max(0,Array.IndexOf(modes,Val("trainer","off")));
    var note=new Label{Left=18,Top=60,Width=430,Height=60,Text=T("仅载入所选修改器，下次启动生效。Ghost / Kerosene 按 F12，LUNA 按 F8。仅用于单人，LUNA 尚需实机验证。","Loads one trainer next launch. Ghost / Kerosene: F12; LUNA: F8. Single-player only; LUNA requires in-game testing.")};
    var ok=new Button{Text=T("保存","Save"),Left=258,Top=126,Width=84,DialogResult=DialogResult.OK};
    var cancel=new Button{Text=T("取消","Cancel"),Left=354,Top=126,Width=94,DialogResult=DialogResult.Cancel};
    dialog.Controls.AddRange(new Control[]{choice,note,ok,cancel});dialog.AcceptButton=ok;dialog.CancelButton=cancel;
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    CheckStopped();
    string mode=modes[choice.SelectedIndex];
    string source=F(@"组件\Kerosene"),mods=F("mods"),plugin=F(@"mods\Kerosene.asi"),parked=plugin+".toolbox-disabled",hook=F(@"mods\ViceHook.dll");
    string pluginHash="F04C2167785F5DB2A87C5D74ABF32A1324BBD65EC05A0CA7735394CDB024FBDD",hookHash="BECFED30AB81B0C15228C0E2239DA8719F4DDD421BAACF4A21E88857A420DD36";
    GuardNormalFile(plugin);GuardNormalFile(parked);GuardNormalFile(hook);GuardNormalFile(F("vodka-profile.txt"));
    var ghostInMods=F(@"mods\ghst-trainer.dll");
    if(File.Exists(ghostInMods))throw new IOException(T("mods 中有手动安装的 Ghost。请先移出它，工具箱不会覆盖。","Move the manually installed Ghost out of mods first. It was not changed."));
    foreach(string f in new[]{plugin,parked})if(File.Exists(f)&&HashFile(f)!=pluginHash)throw new IOException(T("Kerosene 文件不是随包版本，未覆盖。","An unfamiliar Kerosene file was left unchanged."));
    string luna=F(@"mods\worldsmith.dll"); GuardNormalFile(luna);
    if(File.Exists(luna)&&HashFile(luna)!=SharedAddon.LunaHash)throw new IOException(T("mods 中有其他 WorldSmith，未覆盖。请先手动移出。","A different WorldSmith is in mods; move it out first."));
    bool addedLuna=false,removedLuna=false;
    bool movedOut=false,movedIn=false,addedPlugin=false,addedHook=false;
    try {
      if(mode=="ghost")SharedAddon.PrepareVodkaGhost(dir);
      if(mode=="luna"){
        SharedAddon.PrepareLuna(dir,mods);
        if(!File.Exists(luna)){File.Copy(Path.Combine(Directory.GetParent(dir).FullName,@"统一工具箱源码\共享组件\LUNA\worldsmith.dll"),luna);addedLuna=true;}
      }else if(File.Exists(luna)){File.Delete(luna);removedLuna=true;}
      if(mode=="kerosene"){
        Directory.CreateDirectory(mods);
        string bundledPlugin=Path.Combine(source,"Kerosene.asi"),bundledHook=Path.Combine(source,"ViceHook.dll");
        GuardNormalFile(bundledPlugin);GuardNormalFile(bundledHook);
        if(!File.Exists(bundledPlugin)||!File.Exists(bundledHook)||HashFile(bundledPlugin)!=pluginHash||HashFile(bundledHook)!=hookHash||
           (File.Exists(hook)&&HashFile(hook)!=hookHash))throw new IOException(T("Kerosene 或 ViceHook 校验失败。","Kerosene or ViceHook failed integrity checks."));
        CopyMissingTree(Path.Combine(source,"Kerosene"),Path.Combine(mods,"Kerosene"));
        if(!File.Exists(hook)){File.Copy(bundledHook,hook);addedHook=true;}
        if(!File.Exists(plugin)){
          if(File.Exists(parked)){File.Move(parked,plugin);movedIn=true;}
          else{File.Copy(bundledPlugin,plugin);addedPlugin=true;}
        }
      }else if(File.Exists(plugin)){
        if(File.Exists(parked))throw new IOException(T("已存在停用的 Kerosene 副本，未覆盖。","A disabled Kerosene copy already exists; nothing was overwritten."));
        File.Move(plugin,parked);movedOut=true;
      }
      string before;bool had=cfg.TryGetValue("trainer",out before);
      try {Write("trainer",mode);}
      catch{if(had)cfg["trainer"]=before;else cfg.Remove("trainer");throw;}
    }catch{
      if(addedLuna&&File.Exists(luna))File.Delete(luna);
      if(removedLuna&&!File.Exists(luna))File.Copy(Path.Combine(Directory.GetParent(dir).FullName,@"统一工具箱源码\共享组件\LUNA\worldsmith.dll"),luna);
      if(movedOut)File.Move(parked,plugin);
      if(movedIn)File.Move(plugin,parked);
      if(addedPlugin)File.Delete(plugin);
      if(addedHook)File.Delete(hook);
      throw;
    }
    Say(T("下次启动生效。其他 MOD 与存档不变。","Applies next launch. Other mods and saves were not changed."));
   }
 }
 static void GuardNormalFile(string path){
    for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
      if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked path: "+p);
 }

 static string LocalValue(string value){
   switch(value){
     case "max":return "全部逻辑线程";
     case "game":return "使用游戏设置";
     case "off":return "关闭";
     case "on":return "开启";
     case "native":return "原生分辨率";
     case "dlss2":return "DLSS · 2 倍";
     case "dlss3":return "DLSS · 3 倍";
     case "dlss4":return "DLSS · 4 倍";
     case "fsr2":return "FSR · 2 倍";
     case "xess2":return "XeSS · 2 倍";
     case "xess3":return "XeSS · 3 倍";
     case "xess4":return "XeSS · 4 倍";
     case "lsfg2":return "小黄鸭 LSFG · 2 倍";
     case "lsfg3":return "小黄鸭 LSFG · 3 倍";
     case "lsfg4":return "小黄鸭 LSFG · 4 倍";
     default:return value.Replace("-quality"," · 质量").Replace("-balanced"," · 平衡").Replace("-performance"," · 性能");
   }
 }
 void Choose(string key,string label,string[] values,string fallback){
   Idle();bool showCpu=key=="threads"; int shift=showCpu?30:0;using(var form=new Form{Text=label,ClientSize=new Size(460,124+shift),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
    if(showCpu)form.Controls.Add(new Label{Name="LogicalCpuTotal",Left=18,Top=15,Width=422,Height=26,Text=PreloadThreadDialog.CpuLabel(en)}); var c=new ComboBox{Left=18,Top=18+shift,Width=422,DropDownStyle=ComboBoxStyle.DropDownList};c.Items.AddRange(en?(key=="fg"?values.Select(FrameEnglish).ToArray():values):values.Select(LocalValue).ToArray());c.SelectedIndex=Math.Max(0,Array.IndexOf(values,Val(key,fallback)));
    var ok=new Button{Text=T("保存","Save"),Left=258,Top=66+shift,Width=84,DialogResult=DialogResult.OK};
    var cancel=new Button{Text=T("取消","Cancel"),Left=354,Top=66+shift,Width=84,DialogResult=DialogResult.Cancel};
    form.Controls.AddRange(new Control[]{c,ok,cancel});form.AcceptButton=ok;form.CancelButton=cancel;
    if(form.ShowDialog(this)==DialogResult.OK)Write(key,values[c.SelectedIndex]);
   }
 }
 internal static string[] FrameChoices(bool bundled,bool mvfg=false){
   var native=new[]{"game","off","dlss2","dlss3","dlss4","fsr2","xess2","xess3","xess4"};
   if(mvfg)native=native.Concat(new[]{"mvfg2","mvfg3","mvfg4"}).ToArray();
   return bundled?native.Concat(new[]{"lsfg2","lsfg3","lsfg4"}).ToArray():native;
 }
 static string FrameEnglish(string key){
   switch(key){
     case "game":return "Use in-game settings (F10)";
     case "off":return "Off";
     default:return key.Substring(0,key.Length-1).ToUpperInvariant()+" · "+key[key.Length-1]+"×";
   }
 }

 internal static string[] FrameMethods(bool bundled,bool mvfg){
   return FrameChoices(bundled,mvfg).Select(v => v=="game"||v=="off"?v:v.Substring(0,v.Length-1)).Distinct().ToArray();
 }
 internal static string[] FrameValues(string method,bool bundled,bool mvfg){
   return FrameChoices(bundled,mvfg).Where(v=>v==method || (v.Length==method.Length+1&&v.StartsWith(method,StringComparison.Ordinal))).ToArray();
 }
 string FrameMethodLabel(string method){
   switch(method){
     case "game":return T("使用游戏 F10 设置","Use game F10 settings");
     case "off":return T("关闭插帧","Frame generation off");
     case "xess":return "XeSS";
     case "lsfg":return T("小黄鸭 LSFG（外部）","Lossless Scaling LSFG (external)");
     default:return method.ToUpperInvariant();
   }
 }
 Form MakeFrameDialog(bool bundled,bool mvfg,string current,out ComboBox method,out ComboBox ratio,out Button save){
   var d=new Form{Text=T("插帧设置","Frame generation"),ClientSize=new Size(508,238),StartPosition=FormStartPosition.CenterParent,
     FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=Font,BackColor=Color.FromArgb(245,247,249),ForeColor=Color.FromArgb(29,44,60)};
   var m=new ComboBox{Name="VodkaFrameMethod",Left=136,Top=18,Width=345,DropDownStyle=ComboBoxStyle.DropDownList};
   var r=new ComboBox{Name="VodkaFrameMultiplier",Left=136,Top=65,Width=345,DropDownStyle=ComboBoxStyle.DropDownList};
   var hint=new Label{Left=20,Top=109,Width=460,Height=64,ForeColor=Color.FromArgb(77,96,112)};
   var ok=new Button{Text=T("保存","Save"),Left=287,Top=183,Width=90,Height=34,DialogResult=DialogResult.OK};
   var cancel=new Button{Text=T("取消","Cancel"),Left=391,Top=183,Width=90,Height=34,DialogResult=DialogResult.Cancel};
   var methods=FrameMethods(bundled,mvfg);
   m.Items.AddRange(methods.Select(FrameMethodLabel).ToArray());
   string oldMethod=methods.FirstOrDefault(v=>FrameValues(v,bundled,mvfg).Contains(current));
   m.SelectedIndexChanged+=(a,b)=>{
     var key=methods[m.SelectedIndex];var values=FrameValues(key,bundled,mvfg);
     r.Items.Clear();
     foreach(var value in values)r.Items.Add(key=="game"?T("由游戏决定","Controlled by game"):key=="off"?"—":value[value.Length-1]+"×");
     r.SelectedIndex=Math.Max(0,Array.IndexOf(values,current));r.Enabled=values.Length>1;
     hint.Text=key=="xess"?T("非 Intel 显卡最高 2×；较高倍数仍可保存为预设。实际倍率以引擎日志为准。","Non-Intel GPUs are capped at 2×. Higher presets can still be saved; check the engine log for actual output."):
       key=="dlss"?T("实际倍数取决于显卡、驱动和运行库。下次启动生效。","Actual multipliers depend on your GPU, driver and runtime. Applies next launch."):
       key=="lsfg"?T("启用小黄鸭时关闭游戏内插帧，避免叠加。下次启动生效。","Lossless Scaling disables in-game frame generation. Applies next launch."):
       key=="fsr"?T("这版 FSR 每个原生帧生成 1 帧，最高 2×。需要 3×／4× 可选 MVFG；FSR 超分档位不受影响。","This FSR backend inserts one frame (2×). For 3×/4× use MVFG. FSR upscaling presets are unaffected."):
       key=="mvfg"?T("MVFG 搭配 XeSS 超分；已选 XeSS 档位则沿用，否则用平衡。独立缓存，实际倍率看 F6／日志。","MVFG uses XeSS upscaling. Keeps the selected XeSS quality or uses Balanced; separate cache. Check F6 or the log for actual output."):
       T("保存后下次启动生效。","Applies next launch.");
   };
   m.SelectedIndex=Array.IndexOf(methods,oldMethod??"off");
   d.Controls.AddRange(new Control[]{new Label{Text=T("插帧方式","Method"),Left=20,Top=22,Width=108},m,
      new Label{Text=T("插帧倍数","Multiplier"),Left=20,Top=69,Width=108},r,hint,ok,cancel});
   d.AcceptButton=ok;d.CancelButton=cancel;method=m;ratio=r;save=ok;
   return d;
 }

 static readonly string[] SrTypes={"game","off","dlss","fsr","xess"};
 static readonly string[] SrLevels={"quality","balanced","performance"};
 static readonly double[] SrScales={0.667,0.58,0.50};
 static Size SrOutput(string key){
   switch(key){
     case "native":return Size.Empty;
     case "4k":return new Size(3840,2160);
     case "1080p":return new Size(1920,1080);
     case "900p":return new Size(1600,900);
     case "720p":return new Size(1280,720);
     default:return new Size(2560,1440);
   }
 }
 static string SrValue(int type,int level){
   return type<2?SrTypes[type]:SrTypes[type]+"-"+SrLevels[level];
 }
 Form MakeSrDialog(string current,string output,out ComboBox method,out ComboBox input){
   var d=new Form{Text=T("超分设置","Super resolution"),ClientSize=new Size(520,230),StartPosition=FormStartPosition.CenterParent,
     FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=Font,BackColor=Color.FromArgb(245,247,249),ForeColor=Color.FromArgb(29,44,60)};
   var m=new ComboBox{Name="VodkaSrMethod",Left=144,Top=18,Width=348,DropDownStyle=ComboBoxStyle.DropDownList};
   var q=new ComboBox{Name="VodkaSrInput",Left=144,Top=64,Width=348,DropDownStyle=ComboBoxStyle.DropDownList};
   var desc=new Label{Left=20,Top=109,Width=472,Height=58,ForeColor=Color.FromArgb(77,96,112)};
   var ok=new Button{Text=T("保存","Save"),Left=304,Top=172,Width=90,Height=34,DialogResult=DialogResult.OK};
   var cancel=new Button{Text=T("取消","Cancel"),Left=402,Top=172,Width=90,Height=34,DialogResult=DialogResult.Cancel};
   m.Items.AddRange(new object[]{T("使用游戏 F10 设置","Use game F10 settings"),T("关闭超分","Off"),"DLSS","FSR","XeSS"});
   var prior=current.Split('-');int chosen=Math.Max(0,Array.IndexOf(SrTypes,prior[0]));
   int last=prior.Length==2?Math.Max(0,Array.IndexOf(SrLevels,prior[1])):0;
   var target=SrOutput(output);
   string targetText=target.IsEmpty?T("原生输出","native output"):target.Width+"×"+target.Height;
   string[] names={T("质量","Quality"),T("平衡","Balanced"),T("性能","Performance")};
   bool refreshing=false;
   q.SelectedIndexChanged+=(a,b)=>{if(!refreshing&&m.SelectedIndex>=2&&q.SelectedIndex>=0)last=q.SelectedIndex;};
   m.SelectedIndexChanged+=(a,b)=>{
      refreshing=true;q.Items.Clear();
      if(m.SelectedIndex<2)q.Items.Add(m.SelectedIndex==0?T("由游戏决定","Controlled by game"):"—");
      else for(int i=0;i<names.Length;i++){
        double scale=SrScales[i];string pct=Math.Round(scale*100)+"%";
        q.Items.Add(target.IsEmpty?names[i]+" · "+pct:names[i]+" · ≈ "+(int)Math.Round(target.Width*scale)+"×"+(int)Math.Round(target.Height*scale)+" ("+pct+")");
      }
      q.Enabled=m.SelectedIndex>=2;q.SelectedIndex=q.Enabled?last:0;refreshing=false;
      desc.Text=T("当前输出：","Output: ")+targetText+T("。这里是内部渲染分辨率，尺寸为估算；不改变输出分辨率或插帧。",". This is estimated internal rendering resolution. It does not change output resolution or frame generation.");
   };
   m.SelectedIndex=chosen;
   d.Controls.AddRange(new Control[]{new Label{Text=T("超分类型","Upscaler"),Left=20,Top=22,Width=117},m,
     new Label{Text=T("渲染分辨率","Render resolution"),Left=20,Top=68,Width=120},q,desc,ok,cancel});
   d.AcceptButton=ok;d.CancelButton=cancel;method=m;input=q;
   return d;
 }
 bool VerifySrDialog(){
   ComboBox m,q;
   using(var d=MakeSrDialog("xess-performance","1440p",out m,out q)){
     if(m.SelectedIndex!=4||q.SelectedIndex!=2||!q.Enabled||!q.Items[2].ToString().Contains("1280×720"))return false;
     m.SelectedIndex=0;if(q.Enabled||SrValue(m.SelectedIndex,q.SelectedIndex)!="game")return false;
     m.SelectedIndex=1;if(q.Enabled||SrValue(m.SelectedIndex,q.SelectedIndex)!="off")return false;
     m.SelectedIndex=2;if(!q.Enabled||SrValue(m.SelectedIndex,q.SelectedIndex)!="dlss-performance")return false;
   }
   using(var d=MakeSrDialog("fsr-balanced","native",out m,out q)){
     return m.SelectedIndex==3&&q.SelectedIndex==1&&q.Items[1].ToString().EndsWith("58%")&&SrValue(m.SelectedIndex,q.SelectedIndex)=="fsr-balanced";
   }
 }
 void SR(){
   Idle();ComboBox method,input;
   using(var d=MakeSrDialog(Val("sr","game"),Val("res","1440p"),out method,out input))
     if(d.ShowDialog(this)==DialogResult.OK){Write("sr",SrValue(method.SelectedIndex,input.SelectedIndex));Say(T("超分设置已保存，下次启动生效。","Super resolution saved for next launch."));}
 }

 bool VerifyFrameDialog(bool bundled,bool mvfg){
   ComboBox m,r;Button save;
   var methods=FrameMethods(bundled,mvfg);
   using(var d=MakeFrameDialog(bundled,mvfg,"xess4",out m,out r,out save)){
      var expected=new List<string>{"game","off","dlss","fsr","xess"};
      if(mvfg)expected.Add("mvfg");
      if(bundled)expected.Add("lsfg");
      if(!methods.SequenceEqual(expected))return false;
      if(m.SelectedIndex!=4||r.SelectedIndex!=2||!r.Enabled)return false;
      if(mvfg){
        m.SelectedIndex=Array.IndexOf(methods,"mvfg");
        if(r.Items.Count!=3||(string)r.Items[2]!="4×"||FrameValues("mvfg",bundled,true)[2]!="mvfg4")return false;
      }
      if(!methods.SelectMany(key=>FrameValues(key,bundled,mvfg)).SequenceEqual(FrameChoices(bundled,mvfg)))return false;
      m.SelectedIndex=3;if(r.Items.Count!=1||r.Enabled||(string)r.Items[0]!="2×")return false;
      m.SelectedIndex=0;if(r.Items.Count!=1||r.Enabled)return false;
      m.SelectedIndex=1;if(r.Items.Count!=1||r.Enabled)return false;
      m.SelectedIndex=2;if(r.Items.Count!=3||!r.Enabled||FrameValues("dlss",bundled,mvfg)[2]!="dlss4")return false;
      if(bundled){m.SelectedIndex=Array.IndexOf(methods,"lsfg");if(r.Items.Count!=3||!r.Enabled||FrameValues("lsfg",true,mvfg)[2]!="lsfg4")return false;}
   }
   return true;
 }
 bool HasMvfg(){
   try{return File.Exists(F("vodka-mvfg.exe"))&&File.Exists(F(@"xess\libxess.dll"))&&
     HashFile(F("vodka.exe"))=="DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F"&&HashFile(F("vodka-mvfg.exe"))=="DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F";}
   catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 void FG(){
   Idle();ComboBox method,ratio;Button save;
   bool bundled=SharedAddon.HasBundledLossless(dir);
   bool mvfg=HasMvfg();
   using(var d=MakeFrameDialog(bundled,mvfg,Val("fg","off"),out method,out ratio,out save)){
     if(d.ShowDialog(this)==DialogResult.OK){
       var values=FrameValues(FrameMethods(bundled,mvfg)[method.SelectedIndex],bundled,mvfg);
       Write("fg",values[ratio.SelectedIndex]);
       Say(T("插帧设置已保存，下次启动生效。","Frame generation saved for next launch."));
     }
   }
 }

 const string NeuralRuntimeHash="CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED";
 const string NeuralEngineHash="DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F";
 const string VanillaEngineHash="DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F";
 string NeuralRuntime(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"GTA-PortableToolbox\OpenNR\310.9.16-fp16\nvngx_dlssnr.dll");}
 static bool HasHash(string path,string sha){try{return File.Exists(path)&&String.Equals(HashFile(path),sha,StringComparison.Ordinal);}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
 bool NeuralEngineReady(){return HasHash(F("vodka.exe"),VanillaEngineHash)&&HasHash(F("vodka-nr-mvfg.exe"),NeuralEngineHash);}
 void ImportNeural(string p){
   CheckStopped();
   var dst=NeuralRuntime();
   if(!HasHash(p,NeuralRuntimeHash))throw new IOException(T("这不是核对过的 OpenNR 310.9.16 FP16 文件。未更改现有组件。","This is not the verified OpenNR 310.9.16 FP16 file. Existing components were not changed."));
   if(String.Equals(Path.GetFullPath(p),Path.GetFullPath(dst),StringComparison.OrdinalIgnoreCase)){Say(T("组件已就绪。","Runtime is ready."));return;}
   Directory.CreateDirectory(Path.GetDirectoryName(dst));
   var tmp=dst+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
     File.Copy(p,tmp,false);
     if(!HasHash(tmp,NeuralRuntimeHash))throw new IOException(T("复制后校验失败。","Copied runtime failed checksum."));
     if(File.Exists(dst))File.Replace(tmp,dst,null);else File.Move(tmp,dst);
     Say(T("DLSS 5 组件已校验，保存在本机，不进入便携包；普通启动仍关闭。","DLSS 5 runtime verified and stored on this PC. It is not included in the portable bundle and is off for normal launches."));
   }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 void NeuralSettings(){
   CheckStopped();
   using(var d=new Form{Text=T("VODKA · DLSS 5 画面增强","VODKA · DLSS 5 Neural Rendering"),ClientSize=new Size(620,314),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,Font=Font}){
     var info=new Label{Left=18,Top=15,Width=582,Height=73,Text=T("可选功能；不改普通启动、超分或插帧预设。RTX 4060 Laptop 曾验证旧版；0.7.0 尚未进游戏复测。独立启动使用 XeSS 超分与 MVFG 4×，进游戏 F11 开关、Ctrl+F11 对比、F9 查看状态，F10「画面」可调 DLSS 5 强度。","Optional feature; normal launch and saved presets stay unchanged. Verified on RTX 4060 Laptop in the prior release; 0.7.0 is not gameplay-tested. This launch uses XeSS and MVFG 4×. F11 toggles NR; Ctrl+F11 compares; F9 shows status. Adjust intensity in F10 → Picture.")};
     var status=new Label{Left=18,Top=92,Width=582,Height=52};
     var pick=new Button{Left=18,Top=255,Width=134,Height=35,Text=T("导入 OpenNR DLL","Import OpenNR DLL")};
     var sourceLink=new Button{Left=163,Top=255,Width=115,Height=35,Text=T("OpenNR 来源","OpenNR source")};
     var play=new Button{Left=394,Top=255,Width=142,Height=35,DialogResult=DialogResult.OK,Text=T("DLSS 5 启动（4×）","Start DLSS 5 (4×)")};
     var close=new Button{Left=545,Top=255,Width=58,Height=35,DialogResult=DialogResult.Cancel,Text=T("关闭","Close")};
     string oldStrength=Val("nrstrength","game");
     int strengthTicks;
     bool custom=oldStrength.StartsWith("s",StringComparison.Ordinal)&&Int32.TryParse(oldStrength.Substring(1),out strengthTicks);
     strengthTicks=custom?Math.Max(0,Math.Min(40,Int32.Parse(oldStrength.Substring(1)))):20;
     var useSlider=new CheckBox{Left=18,Top=150,Width=308,Height=25,Checked=custom,Text=T("使用工具箱强度（否则用游戏设置）","Use toolbox intensity (otherwise game settings)")};
     var slider=new TrackBar{Name="VodkaNrStrength",Left=18,Top=179,Width=493,Height=49,Minimum=0,Maximum=40,TickFrequency=10,SmallChange=1,LargeChange=5,Value=strengthTicks,Enabled=custom,AccessibleName=T("DLSS 5 强度","DLSS 5 intensity")};
     var number=new Label{Left=515,Top=183,Width=84,Height=27,TextAlign=ContentAlignment.MiddleRight};
     var save=new Button{Left=290,Top=255,Width=94,Height=35,Text=T("保存强度","Save strength")};
     System.Globalization.CultureInfo iv=System.Globalization.CultureInfo.InvariantCulture;
     Action updateStrength=()=>{
       slider.Enabled=useSlider.Checked;
       number.Text=useSlider.Checked?(slider.Value/20m).ToString("0.00",iv):T("游戏设置","Game");
     };
     Action saveStrength=()=>{
       string setting=useSlider.Checked?"s"+slider.Value.ToString(iv):"game";
       if(Val("nrstrength","game")!=setting)Write("nrstrength",setting);
     };
     useSlider.CheckedChanged+=(s,e)=>updateStrength();
     slider.ValueChanged+=(s,e)=>updateStrength();
     save.Click+=(s,e)=>Try(()=>{saveStrength();MessageBox.Show(d,T("已保存，下次用 DLSS 5 启动时生效。","Saved. Applies on the next DLSS 5 launch."),"DLSS 5",MessageBoxButtons.OK,MessageBoxIcon.Information);});
     updateStrength();
     Action refresh=()=>{
       bool engine=NeuralEngineReady(),runtime=HasHash(NeuralRuntime(),NeuralRuntimeHash);
       play.Enabled=engine&&runtime;
       status.Text=!engine?T("当前 VODKA 引擎与此扩展不匹配；普通启动不受影响。","The current VODKA engine is incompatible with this add-on. Normal launch is unaffected."):runtime?T("已验证本机组件。画面增强会占用一些性能。","Local runtime verified. Neural rendering adds GPU cost."):T("请导入 OpenNR 310.9.16 FP16 的 nvngx_dlssnr.dll。工具箱不附带、不自动下载 DLL。","Import OpenNR 310.9.16 FP16 nvngx_dlssnr.dll. This toolbox does not ship or download it.");
     };
     pick.Click+=(s,e)=>{using(var f=new OpenFileDialog{Filter="OpenNR DLL|*.dll",CheckFileExists=true})if(f.ShowDialog(d)==DialogResult.OK){Try(()=>ImportNeural(f.FileName));refresh();}};
     sourceLink.Click+=(s,e)=>Try(()=>Open("https://github.com/clshortfuse/openNR"));
     d.Controls.AddRange(new Control[]{info,status,useSlider,slider,number,pick,sourceLink,save,play,close});d.CancelButton=close;
     refresh();
     if(d.ShowDialog(this)!=DialogResult.OK||!play.Enabled)return;
     saveStrength();
   }
   CheckStopped();
   if(!File.Exists(F("game-dir.txt"))){GameFolder();if(!File.Exists(F("game-dir.txt")))return;}
   Power("start.ps1",true,"-NeuralRendering");
 }
 internal static bool IsZipDrop(IDataObject data){
   var files=data==null?null:data.GetData(DataFormats.FileDrop) as string[];
   return files!=null&&files.Length==1&&String.Equals(Path.GetExtension(files[0]),".zip",StringComparison.OrdinalIgnoreCase);
 }
 void UpdateZip(string p){Idle();if(!String.Equals(Path.GetExtension(p),".zip",StringComparison.OrdinalIgnoreCase)){Say(T("请拖入完整 ZIP，不要拖 EXE。","Drop a complete ZIP, not an EXE."));return;}Power("update-vodka-zip.ps1",false,"-Archive "+Q(p));}
 void Open(string path){Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
 internal void Guide(){Try(()=>Open(F(en?"使用说明.en.txt":"使用说明.txt")));}
 internal void Support(){Try(()=>Open(F("support.html")));}
 internal void Launch(bool x){Try(()=>Start(x,false));}
 void Start(bool x,bool preload){
   Idle();if(!File.Exists(F("game-dir.txt"))){GameFolder();if(!File.Exists(F("game-dir.txt")))return;}
   string fg=Val("fg","off");
   if(fg.StartsWith("mvfg",StringComparison.Ordinal)&&!HasMvfg())throw new IOException(T("当前 VODKA 主引擎或扩展与 MVFG 不匹配，请重选插帧方式。","The current VODKA engine or add-on is incompatible with MVFG. Choose another method."));
   if(!preload&&(fg=="lsfg2"||fg=="lsfg3"||fg=="lsfg4")){
     if(SharedAddon.HasBundledLossless(dir)){
       var exe=SharedAddon.BundledLosslessExe(dir);
       int ratio=fg[4]-'0';
       var settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Lossless Scaling\Settings.xml");
       var game=F("vodka.exe");
       if(!File.Exists(game))throw new IOException(T("找不到 VODKA 主程序。","VODKA executable was not found."));
       if(SharedAddon.BundledLosslessRunning(exe)){
         if(!Toolbox.PrepareLosslessProfile(settings,game,ratio,false))
           throw new IOException(T("请先退出小黄鸭，再启动游戏以应用新倍数。","Exit Lossless Scaling first to apply the new multiplier."));
       } else {
         Toolbox.PrepareLosslessProfile(settings,game,ratio,true);
         SharedAddon.LaunchBundledLossless(exe,true);
       }
       Say(T("已应用内置小黄鸭；等待游戏窗口，游戏内插帧本次关闭：","Bundled Lossless Scaling ready; native frame generation is off for this launch: ")+ratio+"×.");
     }else Say(T("小黄鸭已移除，本次不启用外部插帧。","Lossless Scaling was removed; external frame generation is off."));
   }
   Power("start.ps1",true,(x?"-SeriesX ":"")+(preload?"-Preload":""));
 }
 void GameFolder(){
  Idle();using(var d=new FolderBrowserDialog()){d.Description=T("选择包含 game_scarlett_master.exe 的文件夹","Select the folder containing game_scarlett_master.exe");if(d.ShowDialog(this)!=DialogResult.OK)return;
  if(!File.Exists(Path.Combine(d.SelectedPath,"game_scarlett_master.exe")))throw new IOException(T("找不到游戏程序。","Game executable was not found."));File.WriteAllText(F("game-dir.txt"),d.SelectedPath,new UTF8Encoding(true));Say(T("已保存 VODKA 游戏目录。","VODKA game path saved."));}
 }
 void PickAndDrop(string filter,Action<string> a){Idle();using(var d=new OpenFileDialog{Filter=filter,CheckFileExists=true}){if(d.ShowDialog(this)==DialogResult.OK)a(d.FileName);}}
 void Export(){Idle();using(var d=new SaveFileDialog{Filter="ZIP|*.zip",FileName="VODKA-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".zip",AddExtension=true}){if(d.ShowDialog(this)==DialogResult.OK)Py("migration.py","export "+Q(d.FileName));}}
 void Import(string p){Idle();if(MessageBox.Show(this,T("将替换有匹配项的数据。导入前会保留备份。继续？","Matching data will be replaced and backed up. Continue?"),"VODKA",MessageBoxButtons.YesNo)==DialogResult.Yes)Py("migration.py","import "+Q(p),"YES");}

 void Py(string script,string args,string input=null){Run(P(@"python\python.exe"),"-B -X utf8 "+Q(F(script))+" "+args,false,input);}
 void Power(string file,bool owned,string args){Run(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),"-NoProfile -ExecutionPolicy RemoteSigned -File "+Q(F(file))+" "+args,owned);}
 async void Run(string exe,string args,bool owned,string input=null){
   Idle();Working=true;Say("> "+Path.GetFileName(exe));
   try{
    if(owned)job=new OwnedGameJob();var j=job;
    var info=new ProcessStartInfo(exe,args){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
    info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
    int code=await Task.Run(()=>{using(var p=new Process{StartInfo=info}){p.OutputDataReceived+=(s,e)=>Post(e.Data);p.ErrorDataReceived+=(s,e)=>Post(e.Data);p.Start();
     if(j!=null)try{j.Assign(p);}catch{if(!p.HasExited)p.Kill();throw;}
     p.BeginOutputReadLine();p.BeginErrorReadLine();
     if(input!=null)p.StandardInput.WriteLine(input);p.StandardInput.Close();p.WaitForExit();return p.ExitCode;}});
    Say(code==0?T("已完成。","Complete."):T("未完成，退出码：","Exit code: ")+code);
   }catch(Exception e){Say(e.Message);}
   finally{if(job!=null)job.Dispose();job=null;Working=false;}
 }
}
