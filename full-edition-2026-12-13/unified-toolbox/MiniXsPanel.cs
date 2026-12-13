using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class MiniXsPanel:Form {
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
 string P(string p){return Path.Combine(shared,p);}
 static string Q(string p){return "\""+p.Replace("\"","\\\"")+"\"";}
 void Say(string s){if(!IsDisposed)log.AppendText(s+Environment.NewLine);}
 void Post(string s){if(s==null||IsDisposed||!IsHandleCreated)return;try{BeginInvoke((Action)(()=>Say(s)));}catch(InvalidOperationException){}}
 internal MiniXsPanel(string path,bool? english=null){
   dir=path;root=Path.GetDirectoryName(path);shared=Path.Combine(root,@"统一工具箱源码\共享组件");
   if(File.Exists(F("minixs-profile.txt")))foreach(var line in File.ReadAllLines(F("minixs-profile.txt"))){var s=line.Split(new[]{'='},2);if(s.Length==2)cfg[s[0]]=s[1];}
   en=english??(Val("language","zh-CN")=="en"); Font=new Font("Microsoft YaHei UI",10);
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(24,12,24,12)};
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,96));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,24));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,130));Controls.Add(layout);
   var accent=Color.FromArgb(123,53,77);var ink=Color.FromArgb(29,44,60);var muted=Color.FromArgb(77,96,112);
   var hero=new TableLayoutPanel{Name="MiniXsHero",Dock=DockStyle.Fill,Margin=new Padding(0,0,0,8),ColumnCount=2,RowCount=3};
   hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));hero.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,166));
   foreach(int h in new[]{19,41,23})hero.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   hero.Controls.Add(Heading("MiniXS / WINDOWS",accent,9,true),0,0);
   hero.Controls.Add(Heading(T("工具包","Toolbox"),ink,24,true),0,1);
   hero.Controls.Add(Heading(T("从启动游戏到迁移存档，一个窗口就够了。","Start the game or move saves and settings from one window."),muted,9,false),0,2);
   var badge=Heading(T("WINDOWS · 便携版","WINDOWS · PORTABLE"),accent,9,true);
   badge.Name="MiniXsBadge";badge.BackColor=Color.FromArgb(242,224,232);badge.TextAlign=ContentAlignment.MiddleCenter;badge.Margin=new Padding(10,6,0,5);hero.Controls.Add(badge,1,1);
   var lang=B(en?"简体中文":"English",()=>{Write("language",en?"zh-CN":"en");var hub=FindFormHub();if(hub!=null)hub.ReloadMiniXs();});
   lang.Name="MiniXsLanguage";lang.Dock=DockStyle.Fill;lang.Margin=new Padding(10,1,0,0);lang.Font=new Font(Font.FontFamily,8);
   lang.ForeColor=accent;lang.BackColor=Color.White;lang.FlatStyle=FlatStyle.Flat;lang.FlatAppearance.BorderColor=Color.FromArgb(150,120,135);lang.TextAlign=ContentAlignment.MiddleCenter;
   hero.Controls.Add(lang,1,2);layout.Controls.Add(hero,0,0);
   var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1};layout.Controls.Add(grid,0,1);
   int row=0;
   Page(grid,ref row,T("01   基础设置","01   ESSENTIALS"),true,
      B(T("设置游戏目录","Set game folder"),GameFolder), B(T("离线预热","Offline preload"),()=>Start(false,true)),
      B(T("预热线程数","Preload threads"),()=>Choose("threads",T("预热线程数","Preload threads"),new[]{"auto","max"}.Concat(Enumerable.Range(1,Math.Min(32,Environment.ProcessorCount)).Select(n=>n.ToString())).ToArray(),"auto")),
      B(T("检查运行库","Check runtime"),()=>Power("start.ps1",false,"-Check")),
      B(T("补官方运行库 DLL","Get official runtime DLLs"),()=>{if(MessageBox.Show(this,T("从 Microsoft 下载 MiniXS 所需 D3D12 运行库？","Download MiniXS D3D12 runtime from Microsoft?"),"MiniXS",MessageBoxButtons.YesNo)==DialogResult.Yes)Run(F("MiniXS.exe"),"get-d3d12",false);}),
      B(T("停止当前会话","Stop this session"),()=>{if(job!=null&&MessageBox.Show(this,T("强制停止可能丢失未保存进度。继续？","Force stop may lose unsaved progress. Continue?"),"MiniXS",MessageBoxButtons.YesNo)==DialogResult.Yes)job.Dispose();}));
   var p033=B(T("打开 033 插帧窗口","Open 033 frame-gen window"),()=>{var h=FindFormHub();if(h!=null)h.Open033(en);});p033.Name="Open033Window";
   Page(grid,ref row,T("02   控制、画面与插帧","02   INPUT / DISPLAY / FG"),false,
      B(T("游戏设置 / GTA5 / 手柄 / 自定义","Game / GTA5 / controller / custom"),()=>Choose("input","Input",new[]{"game","gta5","controller","custom"},"game")),
      B(T("打开键位示例","Open bindings example"),()=>Open(F("controls.example.ini"))),
      B(T("导入自定义键位 INI","Import custom bindings INI"),()=>PickAndDrop("INI|*.ini",p=>{if(new FileInfo(p).Length>65536)throw new IOException("INI > 64 KiB");File.Copy(p,F("controls.custom.ini"),true);Write("input","custom");})),
      B(T("F6 HUD 启动时显示","F6 HUD startup visibility"),()=>Choose("hud","HUD",new[]{"off","on"},"off")),
      B(T("输出分辨率","Output resolution"),()=>Choose("res","Resolution",new[]{"native","4k","1440p","1080p","900p","720p"},"1440p")),
      B(T("帧率上限","Base FPS cap"),()=>Choose("fps","Base FPS",new[]{"30","40","60","120"},"30")),
      B(T("光追","Ray tracing"),()=>Choose("rt","Ray tracing",new[]{"game","on","off"},"game")),
      B(T("超分设置","Super resolution"),()=>Choose("sr",T("MiniXS 支持 DLSS / FSR 超分；XeSS 在插帧页","MiniXS supports DLSS / FSR SR; XeSS is available under FG"),new[]{"game","off"}.Concat(new[]{"dlss","fsr"}.SelectMany(x=>new[]{"quality","balanced","performance"}.Select(y=>x+"-"+y))).ToArray(),"game")),
      B(T("插帧方式与倍数","Frame generation"),FG), B(T("打开官方小黄鸭","Open official Lossless Scaling"),()=>Open("steam://run/993090")),
      p033,BundlePrune.ButtonFor(4,en),BundlePrune.ButtonFor(5,en),
      B(T("查询 NVIDIA 着色器堆","Read NVIDIA shader heap"),()=>Run(F("MiniXS.exe"),"nv-profile --exe MiniXS.exe",false)));
   Page(grid,ref row,T("03   修改器与 DLC","03   TRAINER & DLC"),false,
      B(T("Kerosene（F5）/ 关闭","Kerosene (F5) / off"),()=>Choose("trainer","Kerosene",new[]{"off","kerosene"},"off")),
      B(T("豪华版 DLC 补丁\n启用 / 关闭","Ultimate DLC patch\nEnable / disable"),DlcSettings));
   Page(grid,ref row,T("04   存档与字幕","04   SAVES & SUBTITLES"),false,
      B(T("导出迁移包","Export migration ZIP"),Export),
      B(T("导入或拖入迁移包","Import or drop migration ZIP"),()=>PickAndDrop("ZIP|*.zip",Import),Import),
      B(T("字幕显示设置","Caption layout"),()=>Power(@"RadioSub\caption_settings.ps1",false,"")),
      B(T("字幕来源","Subtitle source"),()=>Open("https://github.com/liusihang/Veyra-LocalizationPlus/releases")));
   Page(grid,ref row,T("05   文件管理与更新","05   FILES & UPDATES"),false,
      B(T("更新 MiniXS · 拖入同组 EXE","Update MiniXS · drop matching EXE"),()=>PickAndDrop("MiniXS EXE|*.exe",Update),Update),
      B(T("打开日志目录","Open logs"),()=>{Directory.CreateDirectory(F("logs"));Open(F("logs"));}),
      B(T("MiniXS 项目目录","Open MiniXS folder"),()=>Open(dir)),BundlePrune.ButtonFor(6,en));
   Page(grid,ref row,T("06   联机测试","06   CO-OP"),false,
      B(T("MiniXS 发布页","MiniXS releases"),()=>Open("https://github.com/Androtim/MiniXS/releases")),
      B(T("联机兼容情况","Co-op compatibility"),()=>Say(T("未验证 MiniXS 的联机协议，不混用 LARP 联机 EXE。","MiniXS co-op is unverified. Do not substitute LARP's co-op executable."))),
      B(T("使用说明","Guide"),Guide));
   layout.Controls.Add(Heading(T("操作记录","Operation log"),ink,9,true),0,2);layout.Controls.Add(log,0,3);
   Say(T("MiniXS · 独立配置、管线和存档。","MiniXS · isolated settings, pipelines and saves."));
 }
 UnifiedHub FindFormHub(){for(Control p=Parent;p!=null;p=p.Parent){var h=p as UnifiedHub;if(h!=null)return h;}return null;}
 void Page(TableLayoutPanel g,ref int row,string title,bool first,params Button[] b){CategoryList.Add(g,ref row,title,b,Font,first);CategoryList.EnablePageScroll(this);}
 Label Heading(string value,Color color,int size,bool bold){return new Label{Text=value,ForeColor=color,Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular),Dock=DockStyle.Fill,Margin=Padding.Empty,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};}
 internal bool VerifyLayout(){
   var titles=CategoryList.Titles(this);
   return Controls.Find("MiniXsHero",true).Length==1&&Controls.Find("MiniXsBadge",true).Length==1&&
       Controls.Find("MiniXsLanguage",true).OfType<Button>().Single().Text==(en?"简体中文":"English")&&
       titles.SequenceEqual(en?new[]{"01   ESSENTIALS","02   INPUT / DISPLAY / FG","03   TRAINER & DLC","04   SAVES & SUBTITLES","05   FILES & UPDATES","06   CO-OP"}:
        new[]{"01   基础设置","02   控制、画面与插帧","03   修改器与 DLC","04   存档与字幕","05   文件管理与更新","06   联机测试"});
 }
 Button B(string label,Action a,Action<string> drop=null){
   var b=new Button{Text=label,TextAlign=ContentAlignment.MiddleLeft};
   b.Click+=(s,e)=>Try(a);
   if(drop!=null){b.AllowDrop=true;b.DragEnter+=(s,e)=>{e.Effect=!Working&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;};
    b.DragDrop+=(s,e)=>Try(()=>{var paths=(string[])e.Data.GetData(DataFormats.FileDrop);if(paths.Length!=1)throw new IOException("请选择一个文件。");drop(paths[0]);});}
   operations.Add(b);return b;
 }
 void Try(Action a){try{a();}catch(Exception x){Say(x.Message);MessageBox.Show(this,x.Message,"MiniXS",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
 void Idle(){if(Working||(OtherBusy!=null&&OtherBusy()))throw new IOException(T("请结束游戏或维护任务后再试。","Finish running games and maintenance first."));}
 string Val(string key,string fallback){string s;return cfg.TryGetValue(key,out s)?s:fallback;}
 void Write(string key,string value){
   Idle();cfg[key]=value;var f=F("minixs-profile.txt");var tmp=f+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{File.WriteAllLines(tmp,cfg.Select(x=>x.Key+"="+x.Value),new UTF8Encoding(false));if(File.Exists(f))File.Replace(tmp,f,null);else File.Move(tmp,f);}finally{if(File.Exists(tmp))File.Delete(tmp);}
   Say(key+" = "+value);
 }
 void Choose(string key,string label,string[] values,string fallback){
   Idle();using(var form=new Form{Text=label,ClientSize=new Size(460,124),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
    var c=new ComboBox{Left=18,Top=18,Width=422,DropDownStyle=ComboBoxStyle.DropDownList};c.Items.AddRange(values);c.SelectedIndex=Math.Max(0,Array.IndexOf(values,Val(key,fallback)));
    var ok=new Button{Text=T("保存","Save"),Left=258,Top=66,Width=84,DialogResult=DialogResult.OK};
    var cancel=new Button{Text=T("取消","Cancel"),Left=354,Top=66,Width=84,DialogResult=DialogResult.Cancel};
    form.Controls.AddRange(new Control[]{c,ok,cancel});form.AcceptButton=ok;form.CancelButton=cancel;
    if(form.ShowDialog(this)==DialogResult.OK)Write(key,c.SelectedItem.ToString());
   }
 }
 static string HashFile(string path){using(var hash=System.Security.Cryptography.SHA256.Create())using(var stream=File.OpenRead(path))return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","");}
 void DlcSettings(){
   Idle();var running=Process.GetProcessesByName("MiniXS");try{if(running.Length>0)throw new IOException(T("请先退出正在运行的 MiniXS。","Close MiniXS before changing the DLC patch."));}finally{foreach(var process in running)process.Dispose();}
   const string expected="59D2B44243967EB9593E6FE659A7245FED37DA9BE99D23218AC8C10148A55AC9";
   string source=P(@"豪华补丁\ultimate_dlc_unlock.dll"),target=F(@"mods\ultimate_dlc_unlock.dll");
   if(!File.Exists(source)||HashFile(source)!=expected)throw new IOException(T("豪华版补丁缺失或校验失败。","Ultimate DLC patch is missing or failed verification."));
   if(File.Exists(target)&&HashFile(target)!=expected)throw new IOException(T("MiniXS 中已有不同版本的同名补丁，未作更改。","A different patch already exists; no changes made."));
   bool active=File.Exists(target);
   var answer=MessageBox.Show(this,T("当前：","Currently: ")+(active?T("开启","on"):T("关闭","off"))+T("。\n选“是”启用，选“否”关闭；下次启动生效。实际内容需游戏内验证。",".\nYes: enable; No: disable. Applies on next launch; verify in game."),T("豪华版 DLC","Ultimate DLC"),MessageBoxButtons.YesNoCancel,MessageBoxIcon.Information);
   if(answer==DialogResult.Cancel)return;
   if(answer==DialogResult.Yes&&!active){Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy(source,target,false);}
   if(answer==DialogResult.No&&active)File.Delete(target);
   Say(answer==DialogResult.Yes?T("豪华版 DLC 补丁已启用，下次启动生效。","Ultimate DLC patch enabled for next launch."):T("豪华版 DLC 补丁已关闭。","Ultimate DLC patch disabled."));
 }
 void FG(){Choose("fg",T("倍率是请求值，硬件可能降档","Requested multiplier; hardware may negotiate lower"),new[]{"off","auto2"}.Concat(new[]{"dlss","fsr","xess","mvfg","ditto","lsfg"}.SelectMany(k=>new[]{"2","3","4"}.Select(n=>k+n))).ToArray(),"off");}
 void Open(string path){Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
 internal void Guide(){Try(()=>Open(F("使用说明.txt")));}
 internal void Support(){Try(()=>Open(F("support.html")));}
 internal void Launch(bool x){Try(()=>Start(x,false));}
 void Start(bool x,bool preload){
   Idle();if(!File.Exists(F("game-dir.txt"))){GameFolder();if(!File.Exists(F("game-dir.txt")))return;}
   Power("start.ps1",true,(x?"-SeriesX ":"")+(preload?"-Preload":""));
 }
 void GameFolder(){
  Idle();using(var d=new FolderBrowserDialog()){d.Description=T("选择包含 game_scarlett_master.exe 的文件夹","Select the folder containing game_scarlett_master.exe");if(d.ShowDialog(this)!=DialogResult.OK)return;
  if(!File.Exists(Path.Combine(d.SelectedPath,"game_scarlett_master.exe")))throw new IOException(T("找不到游戏程序。","Game executable was not found."));File.WriteAllText(F("game-dir.txt"),d.SelectedPath,new UTF8Encoding(true));Say(T("已保存 MiniXS 游戏目录。","MiniXS game path saved."));}
 }
 void PickAndDrop(string filter,Action<string> a){Idle();using(var d=new OpenFileDialog{Filter=filter,CheckFileExists=true}){if(d.ShowDialog(this)==DialogResult.OK)a(d.FileName);}}
 void Export(){Idle();using(var d=new SaveFileDialog{Filter="ZIP|*.zip",FileName="MiniXS-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".zip",AddExtension=true}){if(d.ShowDialog(this)==DialogResult.OK)Py("migration.py","export "+Q(d.FileName));}}
 void Import(string p){Idle();if(MessageBox.Show(this,T("将替换有匹配项的数据。导入前会保留备份。继续？","Matching data will be replaced and backed up. Continue?"),"MiniXS",MessageBoxButtons.YesNo)==DialogResult.Yes)Py("migration.py","import "+Q(p),"YES");}
 void Update(string p){Idle();Py("update.py",Q(p));}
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