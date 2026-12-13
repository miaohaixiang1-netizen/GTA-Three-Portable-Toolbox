using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

internal sealed class JaxeToolbox : Form {
    static readonly Color Bg=Color.FromArgb(245,247,249), Pane=Color.White, Ink=Color.FromArgb(36,47,55), Accent=Color.FromArgb(224,201,153), Muted=Color.FromArgb(101,113,120);
    const string Version="v2026.12.12.2", Sha="FF4C1C6741747C794B32D2AA4AB551F59467D766BEE9C34AF754DB5337B1D233";
    readonly string Root;
    readonly string Native;
    internal Func<bool> OtherEditionBusy;
    internal Action CategoryChanged;
    internal bool UnifiedWorking {get{return Active(launcher);}}
    static bool Active(Process p){try{return p!=null&&!p.HasExited;}catch(InvalidOperationException){return false;}}

    const string Release="https://git.gtahub.st/MrEikka/jaxe/releases";
    const string Subtitle="https://github.com/liusihang/Veyra-LocalizationPlus/releases";
    bool en;
    TableLayoutPanel grid;
    Label status;
    Process launcher;
    string T(string cn,string english){return en?english:cn;}
    static string Hash(string path){using(var s=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","");}
    bool Verify(){
        if(!File.Exists(Path.Combine(Native,@"bin\jaxe.exe"))||Hash(Path.Combine(Native,@"bin\jaxe.exe"))!=Sha)return false;
        if(File.ReadAllText(Path.Combine(Native,"version.txt")).Trim().TrimStart('v')!=Version.Substring(1))return false;
        foreach(string p in new[]{@"bin\D3D12\D3D12Core.dll",@"bin\SDL3.dll",@"bin\xess\libxess.dll",@"bin\xess\libxess_fg.dll",@"bin\xess\libxell.dll","jaxe.ps1","jaxe-en.ps1"})if(!File.Exists(Path.Combine(Native,p)))return false;
        return true;
    }
    TextBox history;
    LinkLabel support;
    internal JaxeToolbox(string dir){
        Root=dir; Native=dir;
        MinimumSize=new Size(775,735);Size=new Size(940,830);StartPosition=FormStartPosition.CenterScreen;
        BackColor=Bg;ForeColor=Ink;Font=new Font("Microsoft YaHei UI",10);
        string icon=Path.Combine(Native,"jaxe.ico");if(File.Exists(icon))Icon=new Icon(icon);
        Draw();
    }
    internal void UnifiedGuide(){Shell(Path.Combine(Root,en?"使用说明.en.txt":"使用说明.txt"));}
    internal void UnifiedSupport(){Shell(SupportPage());}
    internal void UnifiedStart(){try{if(AllowUnifiedAction())OpenLauncher();}catch(Exception ex){Speak(ex.Message);MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
    void Draw(){
        string preserved=history==null?"":history.Text;
        SuspendLayout();
        while(Controls.Count>0)Controls[0].Dispose();
        Text=T("JAXE AMD · 工具包","JAXE AMD · Toolbox");
        var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=false,BackColor=Bg};Controls.Add(scroll);
        grid=new TableLayoutPanel{Dock=DockStyle.Top,Height=820,ColumnCount=3,RowCount=16,Padding=new Padding(24,17,24,15)};
        for(int i=0;i<3;i++)grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        foreach(int height in new[]{26,47,26,29,54,28,54,28,54,54,28,54,28,54,0,25})
            grid.RowStyles.Add(height==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,height));
        scroll.Controls.Add(grid);
        var eyebrow=LabelFor("JAXE  /  WINDOWS",Accent,9,true);
        grid.Controls.Add(eyebrow,0,0);grid.SetColumnSpan(eyebrow,2);
        var badge=LabelFor("AMD  ·  "+Version,Accent,9,true);
        badge.TextAlign=ContentAlignment.MiddleRight;grid.Controls.Add(badge,2,0);
        var heading=LabelFor(T("工具包","Toolbox"),Ink,24,true);
        grid.Controls.Add(heading,0,1);grid.SetColumnSpan(heading,2);
        var toggle=Add(2,1,en?"简体中文":"English",()=>{en=!en;Draw();});
        toggle.TextAlign=ContentAlignment.MiddleCenter;toggle.Anchor=AnchorStyles.Right;toggle.Size=new Size(145,30);
        var sub=LabelFor(T("从启动到迁移存档，一个窗口就够了。","A single place to launch, back up and maintain JAXE."),Muted,9,false);
        grid.Controls.Add(sub,0,2);grid.SetColumnSpan(sub,3);
        Section(3,T("01   基础设置","01   Essentials"));
        var start=Add(0,4,T("打开新版启动器\n画面、帧生成与键鼠设置","Open JAXE launcher\nGraphics, frame generation and controls"),OpenLauncher);
        start.Visible=false;
        Add(0,4,T("校验运行库\n核对原版引擎和必需文件","Verify core files\nCheck upstream engine and dependencies"),()=>Speak(Verify()?T("原版引擎与必需文件校验通过。","Stock engine and required files verified."):T("校验失败，请重新完整解压。","Verification failed. Extract the entire bundle again.")));
        Add(1,4,T("查看官方新版\n只打开发布页","Check upstream releases\nOpen the release page"),()=>Shell(Release));
        Section(5,T("02   控制与画面","02   Controls and graphics"));
        Add(0,6,T("键鼠 / 手柄\n游戏自带设置","Keyboard / controller\nNative settings"),()=>OpenLauncherPage(3));
        Add(1,6,T("帧生成设置\nFSR / Intel XeSS","Frame generation\nFSR / Intel XeSS"),()=>OpenLauncherPage(1));
        var warm=Add(2,6,T("预热线程数\n自动 / 手选","Preload CPU threads\nAuto / manual"),()=>PreloadThreadDialog.Show(this,Root,en,Speak)); var warmMenu=new ContextMenuStrip();warmMenu.Items.Add(T("打开独立着色器缓存","Open dedicated shader cache"),null,(a,b)=>Folder("cache"));warm.ContextMenuStrip=warmMenu;
        Section(7,T("03   文件与维护","03   Files and maintenance"));
        Add(0,8,T("备份存档与设置 ZIP","Back up saves and settings ZIP"),Backup);
        Add(1,8,T("导入存档 / 设置\n使用 JAXE 原生迁移","Import saves / settings\nUse JAXE native migration"),()=>OpenLauncherPage(4));
        Add(2,8,T("打开存档与设置目录","Open local data"),()=>Folder("data"));
        Add(0,9,T("字幕设置\n内置多库追踪","Subtitle settings\nBuilt-in recognizer"),()=>SharedAddon.OpenCaptionSettings(Native));
        Add(1,9,T("字幕使用说明","Subtitle guide"),()=>Shell(Path.Combine(Root,en?"使用说明.en.txt":"使用说明.txt")));
        Add(2,9,T("使用说明","Read the guide"),()=>Shell(Path.Combine(Root,en?"使用说明.en.txt":"使用说明.txt"))).Name="GuideEntry";
        Section(10,T("04   诊断与更新","04   Diagnostics and updates"));
        Add(0,11,T("打开日志目录","Open logs folder"),()=>Folder("logs"));
        Add(1,11,T("查看本次更新","Read the changelog"),()=>Shell(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"更新日志.txt")));
        Add(2,11,T("安装豪华版补丁\n兼容性待测试","Install deluxe patch\nCompatibility unverified"),()=>InstallAddon("豪华补丁",new[]{"ultimate_dlc_unlock.dll"}));
        Section(12,T("05   附加工具（兼容性待测）","05   Add-ons (compatibility unverified)"));
        Add(0,13,T("打开 JAXE 文件夹","Open JAXE folder"),()=>Shell(Root));
        var trainerEntry=Add(1,13,SharedAddon.TrainerLabel(Native,"JAXE",en),()=>SharedAddon.TrainerSettings(Native,"JAXE",en,TopLevelControl as Form??this,Speak));
        trainerEntry.Name="TrainerSelector";
        trainerEntry.Click+=(sender,args)=>trainerEntry.Text=SharedAddon.TrainerLabel(Native,"JAXE",en);
        Add(2,13,T("小黄鸭 LSFG\n手动打开","Lossless Scaling\nOpen manually"),()=>Shell(SharedAddon.Lossless(Root))).Name="OpenBundledLossless";
        var logbox=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0,4,0,4),RowCount=2,ColumnCount=1};
        logbox.RowStyles.Add(new RowStyle(SizeType.Absolute,23));logbox.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        logbox.Controls.Add(LabelFor(T("操作记录","Activity log"),Ink,9,true),0,0);
        history=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Margin=new Padding(0),BackColor=Bg,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,Font=new Font(Font.FontFamily,9)};
        history.Text=preserved.Length>0?preserved:T("准备就绪。请选择上方功能。","Ready. Choose an action above.");logbox.Controls.Add(history,0,1);
        grid.Controls.Add(logbox,0,14);grid.SetColumnSpan(logbox,3);
        var footer=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),ColumnCount=2,RowCount=1};
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        status=LabelFor(T("AMD 原版引擎   ·   不自动更新   ·   不带预置存档","AMD upstream engine  ·  No auto-updates  ·  No bundled saves"),Muted,9,false);
        status.AutoEllipsis=true;footer.Controls.Add(status,0,0);
        support=new LinkLabel{Name="SupportProject",Text=T("支持项目","Support project"),Dock=DockStyle.Fill,AutoSize=true,TextAlign=ContentAlignment.MiddleRight,
            Margin=new Padding(12,0,0,0),Font=status.Font,LinkColor=Muted,VisitedLinkColor=Muted,ActiveLinkColor=Accent,LinkBehavior=LinkBehavior.HoverUnderline,TabStop=true};
        support.LinkClicked+=(s,e)=>{try{Shell(SupportPage());}catch(Exception ex){Speak(ex.Message);}};
        footer.Controls.Add(support,1,0);support.Visible=false;grid.Controls.Add(footer,0,15);grid.SetColumnSpan(footer,3);
        ReflowActions(start,toggle,eyebrow,badge,heading,sub,logbox,footer);
        UnifiedHub.ApplyGroupTheme(this,2);ResumeLayout();if(CategoryChanged!=null)CategoryChanged();
    }
    void ReflowActions(Button start,Button toggle,Label eyebrow,Label badge,Label heading,Label sub,Control logbox,Control footer){
        var items=grid.Controls.OfType<Button>().Where(x=>x!=start&&x!=toggle&&x.Name!="GuideEntry").OrderBy(x=>grid.GetRow(x)).ThenBy(x=>grid.GetColumn(x)).ToArray();
        var rows=items.Select(x=>grid.GetRow(x)).ToArray();
        var removed=grid.Controls.Cast<Control>().Where(x=>!(x is Button)&&x!=eyebrow&&x!=badge&&x!=heading&&x!=sub&&x!=logbox&&x!=footer).ToArray();
        grid.SuspendLayout();grid.Controls.Clear();foreach(var c in removed)c.Dispose();start.Dispose();
        grid.ColumnStyles.Clear();grid.ColumnCount=1;grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.RowStyles.Clear();
        var header=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=3,Margin=new Padding(0)};header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,165));
        foreach(int h in new[]{24,48,27})header.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        header.SetColumnSpan(eyebrow,1);header.SetColumnSpan(badge,1);header.SetColumnSpan(heading,1);header.SetColumnSpan(toggle,1);header.SetColumnSpan(sub,2);
        header.Controls.Add(eyebrow,0,0);header.Controls.Add(badge,1,0);header.Controls.Add(heading,0,1);header.Controls.Add(toggle,1,1);header.Controls.Add(sub,0,2);
        string[] names={T("01   基础设置","01   ESSENTIALS"),T("02   控制、画面与插帧","02   INPUT / DISPLAY / FG"),T("03   修改器与 DLC","03   TRAINER & DLC"),T("04   存档与字幕","04   SAVES & SUBTITLES"),T("05   文件管理与更新","05   FILES & UPDATES")};
        grid.RowCount=1+names.Length*2+2;int row=0;
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,99));grid.Controls.Add(header,0,row++);
        for(int g=0;g<names.Length;g++){
            int category=g;var entries=items.Where((x,i)=>{
                bool deluxe=x.Text.Contains("豪华版")||x.Text.Contains("deluxe");
                bool trainer=x.Name=="TrainerSelector";
                bool lossless=x.Text.Contains("小黄鸭")||x.Text.Contains("Lossless");
                if(category==0)return rows[i]==4;
                if(category==1)return rows[i]==6||lossless;
                if(category==2)return deluxe||trainer;
                if(category==3)return rows[i]==8||rows[i]==9;
                return (rows[i]==11&&!deluxe)||(rows[i]==13&&!trainer&&!lossless);
            }).ToArray();
            if(g==1)entries=entries.Concat(new[]{SharedAddon.Open033Button(en,Speak),BundlePrune.ButtonFor(4,en),BundlePrune.ButtonFor(5,en)}).ToArray();
            if(g==4)entries=entries.Concat(new[]{BundlePrune.ButtonFor(2,en),CacheMaintenance.Make(this,Root,"JAXE",en,Speak)}).ToArray();
            if(g==2){
                var netease=new Button{Name=NetEaseRadio.ButtonName,Text=NetEaseRadio.Label(en),TextAlign=ContentAlignment.MiddleLeft};
                netease.Click+=(sender,e)=>{try{if(AllowUnifiedAction())NetEaseRadio.ShowSettings(this,Native,en,Speak);}catch(Exception ex){Speak(ex.Message);MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
                entries=entries.Concat(new[]{netease,QQRadioSettings.MakeButton(en,()=>{try{if(AllowUnifiedAction())QQRadioSettings.Show(this,Native,en,Speak);}catch(Exception ex){Speak(ex.Message);MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}})}).ToArray();
            }
            CategoryList.Add(grid,ref row,names[g],entries,Font,g==0);
        }
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,145));grid.Controls.Add(logbox,0,row++);grid.RowStyles.Add(new RowStyle(SizeType.Absolute,25));grid.Controls.Add(footer,0,row++);grid.ResumeLayout(true);
    }
    void InstallAddon(string name,string[] files){
        if(Process.GetProcessesByName("jaxe").Any(p=>{p.Dispose();return true;}))throw new InvalidOperationException(T("请先退出 JAXE 游戏，再安装附加工具。","Close JAXE before installing an add-on."));
        string source=Path.Combine(Root,"附加工具",name), destination=Path.Combine(Native,"mods");
        foreach(string file in files)if(!File.Exists(Path.Combine(source,file)))throw new FileNotFoundException(T("附加文件缺失：","Add-on file missing: ")+file);
        Directory.CreateDirectory(destination);
        foreach(string file in files){string target=Path.Combine(destination,file);if(File.Exists(target))File.Copy(target,target+".backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"),false);File.Copy(Path.Combine(source,file),target,true);}
        Speak(T("已安装到 JAXE mods；重启游戏，兼容性尚待验证：","Installed in JAXE mods; restart and verify compatibility: ")+name);
    }

    static string SharedPython(string dir,string app){
        var local=Path.Combine(dir,"python",app);
        if(File.Exists(local))return local;
        var parent=Directory.GetParent(dir);
        return parent==null?local:Path.Combine(parent.FullName,"统一工具箱源码","共享组件","python",app);
    }
    string SupportPage(){return Path.Combine(Native,"support.html");}
    Label LabelFor(string value,Color color,float size,bool bold){
        return new Label{Text=value,Dock=DockStyle.Fill,Margin=new Padding(2,0,2,0),ForeColor=color,Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft};
    }
    void Section(int row,string title){
        var l=LabelFor(title,Accent,10,true);grid.Controls.Add(l,0,row);grid.SetColumnSpan(l,3);
    }
    Button Add(int col,int row,string title,Action action){
        var b=new Button{Text=title,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,Margin=new Padding(2,4,7,5),BackColor=Bg,ForeColor=Ink,
            TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(12,0,0,0),Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(225,233,237);
        b.Click+=(s,e)=>{try{if(AllowUnifiedAction())action();}catch(Exception ex){Speak(ex.Message);MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
        grid.Controls.Add(b,col,row);return b;
    }
    void Speak(string message){history.AppendText(Environment.NewLine+"["+DateTime.Now.ToString("HH:mm:ss")+"] "+message);}

    static void Shell(string target){Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
    void Folder(string name){string p=Path.Combine(Native,name);Directory.CreateDirectory(p);Shell(p);}
    void OpenLauncher(){OpenLauncherPage(0);}
    void OpenLauncherPage(int page){
        if(launcher!=null&&!launcher.HasExited){Speak(T("启动器已经打开。","Launcher is already open."));return;}
        if(!Verify())throw new InvalidOperationException(T("引擎版本或必需文件不匹配。","Wrong engine version or missing files."));
        string p=Path.Combine(Native,en?"jaxe-en.ps1":"jaxe.ps1");
        string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
        launcher=Process.Start(new ProcessStartInfo(exe,"-NoProfile -ExecutionPolicy RemoteSigned -File \""+p+"\" -ToolboxPage "+page){UseShellExecute=false,WorkingDirectory=Native});
        Speak(T("启动器已打开：画面、帧生成、输入、迁移在原版启动器中操作。","Launcher opened: graphics, frame generation, inputs and migration are managed there."));
    }
    static bool IsReparse(string f){return (File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0;}
    static void AddData(ZipArchive z,string dir,string rel,int depth){
        if(depth>16||IsReparse(dir))return;
        foreach(string f in Directory.GetFiles(dir)){
            if(!IsReparse(f))z.CreateEntryFromFile(f,rel+"/"+Path.GetFileName(f),CompressionLevel.Optimal);
        }
        foreach(string sub in Directory.GetDirectories(dir))AddData(z,sub,rel+"/"+Path.GetFileName(sub),depth+1);
    }
    void Backup(){
        if((launcher!=null&&!launcher.HasExited)||Process.GetProcessesByName("jaxe").Length>0)throw new InvalidOperationException(T("请先退出 JAXE 和启动器，再备份。","Close JAXE and its launcher before backing up."));
        string data=Path.Combine(Native,"data"), ini=Path.Combine(Native,"jaxe.ini");
        if(!Directory.Exists(data)&&!File.Exists(ini))throw new InvalidOperationException(T("还没有本地存档或设置可备份。","No local saves or settings to back up yet."));
        using(var dlg=new SaveFileDialog{Filter="ZIP (*.zip)|*.zip",AddExtension=true,OverwritePrompt=false,FileName="JAXE-backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".zip"}){
            if(dlg.ShowDialog(TopLevelControl??this)!=DialogResult.OK)return;
            if(File.Exists(dlg.FileName))throw new IOException(T("请选择一个新的文件名。","Choose a new name."));
            string tmp=dlg.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var f=new FileStream(tmp,FileMode.CreateNew))using(var z=new ZipArchive(f,ZipArchiveMode.Create)){
                    if(File.Exists(ini)&&!IsReparse(ini))z.CreateEntryFromFile(ini,"jaxe.ini",CompressionLevel.Optimal);
                    if(Directory.Exists(data))AddData(z,data,"data",0);
                }
                using(var z=ZipFile.OpenRead(tmp))if(z.Entries.Count==0)throw new IOException(T("备份没有可写入的文件。","There were no eligible files."));
                File.Move(tmp,dlg.FileName);
                Speak(T("已保存备份。备份可能含本机路径，请勿直接公开。","Backup saved. It may contain local paths; keep it private."));
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
    bool AllowUnifiedAction(){
        if(OtherEditionBusy==null || !OtherEditionBusy())return true;
        Speak(T("另一组的操作还没结束，请稍后再试。","Finish the operation in the other edition first."));return false;
    }
    internal bool VerifyIntegrated(){
        if(!Verify()||!File.Exists(SupportPage())||!File.Exists(Path.Combine(Root,"使用说明.txt"))||!SharedAddon.CaptionsPresent(Native))return false;
        if(grid.Controls.OfType<Panel>().Where(x=>!(x is FlowLayoutPanel)).Sum(x=>x.Controls.OfType<FlowLayoutPanel>().Sum(y=>y.Controls.OfType<Button>().Count()))!=23 || support.Text!="支持项目")return false;
        en=true;Draw();
        bool ok=grid.Controls.OfType<Panel>().Where(x=>!(x is FlowLayoutPanel)).Sum(x=>x.Controls.OfType<FlowLayoutPanel>().Sum(y=>y.Controls.OfType<Button>().Count()))==23&&CategoryList.HasUniquePageButton(this,2,NetEaseRadio.ButtonName)&&support.Text=="Support project"&&UnifiedHub.CheckRemovalRoutes(this,2)&&CategoryList.HasUniquePageButton(this,1,"Open033Window")&&Controls.Find("Open033Window",true)[0].Text=="Open 033 frame-gen window";
        en=false;Draw();return ok;
    }
}
