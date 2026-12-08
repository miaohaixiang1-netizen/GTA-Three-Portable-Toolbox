using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

internal sealed class JaxeToolbox : Form {
    static readonly Color Bg=Color.FromArgb(13,19,24), Pane=Color.FromArgb(26,37,47), Ink=Color.FromArgb(238,246,249), Accent=Color.FromArgb(110,226,201), Muted=Color.FromArgb(165,189,200);
    const string Version="v2026.12.08.3", Sha="0E6F866AFD01B16F7EB00144E77D559BFE8861328CD7183B9D98A59A1C40FC07";
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static string ChangelogPath(){
        var folder=Directory.GetParent(Root.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar));
        if(folder!=null && File.Exists(Path.Combine(folder.FullName,"打开三组便携工具箱.exe"))){
            var shared=Path.Combine(folder.FullName,"更新日志.txt");
            if(File.Exists(shared))return shared;
        }
        return Path.Combine(Root,"更新日志.txt");
    }
    static readonly string Native=Path.Combine(Root,"JAXE");
    const string Release="https://git.gtahub.st/MrEikka/jaxe/releases";
    const string Subtitle="https://github.com/liusihang/Veyra-LocalizationPlus/releases";
    bool en;
    TableLayoutPanel grid;
    Label status;
    Process launcher;
    Process subtitleInstall;
    string T(string cn,string english){return en?english:cn;}
    static string Hash(string path){using(var s=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","");}
    static bool Verify(){
        if(!File.Exists(Path.Combine(Native,@"bin\jaxe.exe"))||Hash(Path.Combine(Native,@"bin\jaxe.exe"))!=Sha)return false;
        if(File.ReadAllText(Path.Combine(Native,"version.txt")).Trim().TrimStart('v')!=Version.Substring(1))return false;
        foreach(string p in new[]{@"bin\D3D12\D3D12Core.dll",@"bin\SDL3.dll",@"bin\xess\libxess.dll",@"bin\xess\libxess_fg.dll",@"bin\xess\libxell.dll","jaxe.ps1","jaxe-en.ps1"})if(!File.Exists(Path.Combine(Native,p)))return false;
        return true;
    }
    TextBox history;
    LinkLabel support;
    JaxeToolbox(){
        MinimumSize=new Size(775,735);Size=new Size(940,830);StartPosition=FormStartPosition.CenterScreen;
        BackColor=Bg;ForeColor=Ink;Font=new Font("Microsoft YaHei UI",10);
        string icon=Path.Combine(Native,"jaxe.ico");if(File.Exists(icon))Icon=new Icon(icon);
        Draw();
    }
    void Draw(){
        string preserved=history==null?"":history.Text;
        SuspendLayout();
        while(Controls.Count>0)Controls[0].Dispose();
        Text=T("JAXE AMD · 便携工具箱","JAXE AMD · Portable Toolbox");
        grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=16,Padding=new Padding(24,17,24,15)};
        for(int i=0;i<3;i++)grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        foreach(int height in new[]{26,47,26,29,54,28,54,28,54,54,28,54,28,54,0,25})
            grid.RowStyles.Add(height==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,height));
        Controls.Add(grid);
        var eyebrow=LabelFor("JAXE  /  WINDOWS",Accent,9,true);
        grid.Controls.Add(eyebrow,0,0);grid.SetColumnSpan(eyebrow,2);
        var badge=LabelFor("AMD  ·  "+Version,Accent,9,true);
        badge.TextAlign=ContentAlignment.MiddleRight;grid.Controls.Add(badge,2,0);
        var heading=LabelFor(T("便携工具箱","Portable Toolbox"),Ink,24,true);
        grid.Controls.Add(heading,0,1);grid.SetColumnSpan(heading,2);
        var toggle=Add(2,1,en?"简体中文":"English",()=>{en=!en;Draw();});
        toggle.TextAlign=ContentAlignment.MiddleCenter;toggle.Anchor=AnchorStyles.Right;toggle.Size=new Size(145,30);
        var sub=LabelFor(T("从启动到迁移存档，一个窗口就够了。","A single place to launch, back up and maintain JAXE."),Muted,9,false);
        grid.Controls.Add(sub,0,2);grid.SetColumnSpan(sub,3);
        Section(3,T("01   启动游戏","01   Launch"));
        var start=Add(0,4,T("打开新版启动器\n画面、帧生成与键鼠设置","Open JAXE launcher\nGraphics, frame generation and controls"),OpenLauncher);
        start.BackColor=Accent;start.ForeColor=Bg;
        Add(1,4,T("校验运行库\n核对原版引擎和必需文件","Verify core files\nCheck upstream engine and dependencies"),()=>Speak(Verify()?T("原版引擎与必需文件校验通过。","Stock engine and required files verified."):T("校验失败，请重新完整解压。","Verification failed. Extract the entire bundle again.")));
        Add(2,4,T("查看官方新版\n只打开发布页","Check upstream releases\nOpen the release page"),()=>Shell(Release));
        Section(5,T("02   控制与画面","02   Controls and graphics"));
        Add(0,6,T("键鼠 / 手柄\n游戏自带设置","Keyboard / controller\nNative settings"),()=>OpenLauncherPage(3));
        Add(1,6,T("帧生成设置\nFSR / Intel XeSS","Frame generation\nFSR / Intel XeSS"),()=>OpenLauncherPage(1));
        Add(2,6,T("打开独立着色器缓存","Open dedicated shader cache"),()=>Folder("cache"));
        Section(7,T("03   文件与维护","03   Files and maintenance"));
        Add(0,8,T("备份存档与设置 ZIP","Back up saves and settings ZIP"),Backup);
        Add(1,8,T("导入存档 / 设置\n使用 JAXE 原生迁移","Import saves / settings\nUse JAXE native migration"),()=>OpenLauncherPage(4));
        Add(2,8,T("打开存档与设置目录","Open local data"),()=>Folder("data"));
        var import=Add(0,9,T("安装字幕包\n选择或拖入 ZIP / 分卷","Import subtitles\nChoose or drop a ZIP / volume"),ChooseSubtitles);
        import.AllowDrop=true;
        import.DragEnter+=(sender,e)=>{var a=e.Data.GetData(DataFormats.FileDrop) as string[];e.Effect=a!=null && a.Length==1 && ValidSubtitle(a[0])?DragDropEffects.Copy:DragDropEffects.None;};
        import.DragDrop+=(sender,e)=>{var a=e.Data.GetData(DataFormats.FileDrop) as string[];if(a!=null && a.Length==1)TrySubtitle(a[0]);};
        Add(1,9,T("字幕下载及说明","Subtitle downloads and guide"),()=>Shell(Subtitle));
        Add(2,9,T("使用说明","Read the guide"),()=>Shell(Path.Combine(Root,"使用说明.txt")));
        Section(10,T("04   诊断与更新","04   Diagnostics and updates"));
        Add(0,11,T("打开日志目录","Open logs folder"),()=>Folder("logs"));
        Add(1,11,T("查看本次更新","Read the changelog"),()=>Shell(ChangelogPath()));
        Section(12,T("05   附加工具（兼容性待测）","05   Add-ons (compatibility unverified)"));
        Add(0,13,T("豪华补丁\n安装（原为 Darner）","Ultimate DLC patch\nInstall (originally for Darner)"),()=>InstallAddon("豪华补丁",new[]{"ultimate_dlc_unlock.dll"}));
        Add(1,13,T("中文修改器\n安装（原为 LARP）","Chinese trainer\nInstall (originally for LARP)"),()=>InstallAddon("修改器",new[]{"ghst-trainer.dll","ghst-trainer.ini"}));
        Add(2,13,T("小黄鸭 LSFG\n手动打开","Lossless Scaling\nOpen manually"),()=>Shell(Path.Combine(Root,@"附加工具\LosslessScaling\LosslessScaling.exe")));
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
        footer.Controls.Add(support,1,0);grid.Controls.Add(footer,0,15);grid.SetColumnSpan(footer,3);
        ResumeLayout();
    }
    void InstallAddon(string name,string[] files){
        if(Process.GetProcessesByName("jaxe").Any(p=>{p.Dispose();return true;}))throw new InvalidOperationException(T("请先退出 JAXE 游戏，再安装附加工具。","Close JAXE before installing an add-on."));
        string source=Path.Combine(Root,"附加工具",name), destination=Path.Combine(Native,"mods");
        foreach(string file in files)if(!File.Exists(Path.Combine(source,file)))throw new FileNotFoundException(T("附加文件缺失：","Add-on file missing: ")+file);
        Directory.CreateDirectory(destination);
        foreach(string file in files){string target=Path.Combine(destination,file);if(File.Exists(target))File.Copy(target,target+".backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"),false);File.Copy(Path.Combine(source,file),target,true);}
        Speak(T("已安装到 JAXE mods；重启游戏，兼容性尚待验证：","Installed in JAXE mods; restart and verify compatibility: ")+name);
    }
    static string SupportPage(){return Path.Combine(Native,"support.html");}
    Label LabelFor(string value,Color color,float size,bool bold){
        return new Label{Text=value,Dock=DockStyle.Fill,Margin=new Padding(2,0,2,0),ForeColor=color,Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft};
    }
    void Section(int row,string title){
        var l=LabelFor(title,Accent,10,true);grid.Controls.Add(l,0,row);grid.SetColumnSpan(l,3);
    }
    Button Add(int col,int row,string title,Action action){
        var b=new Button{Text=title,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,Margin=new Padding(2,4,7,5),BackColor=Pane,ForeColor=Ink,
            TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(12,0,0,0),Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderColor=Color.FromArgb(53,75,87);
        b.Click+=(s,e)=>{try{action();}catch(Exception ex){Speak(ex.Message);MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
        grid.Controls.Add(b,col,row);return b;
    }
    void Speak(string message){history.AppendText(Environment.NewLine+"["+DateTime.Now.ToString("HH:mm:ss")+"] "+message);}

    static void Shell(string target){Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
    static void Folder(string name){string p=Path.Combine(Native,name);Directory.CreateDirectory(p);Shell(p);}
    void OpenLauncher(){OpenLauncherPage(0);}
    void OpenLauncherPage(int page){
        if(launcher!=null&&!launcher.HasExited){Speak(T("启动器已经打开。","Launcher is already open."));return;}
        if(!Verify())throw new InvalidOperationException(T("引擎版本或必需文件不匹配。","Wrong engine version or missing files."));
        string p=Path.Combine(Native,en?"jaxe-en.ps1":"jaxe.ps1");
        string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
        launcher=Process.Start(new ProcessStartInfo(exe,"-NoProfile -ExecutionPolicy RemoteSigned -File \""+p+"\" -ToolboxPage "+page){UseShellExecute=false,WorkingDirectory=Native});
        Speak(T("启动器已打开：画面、帧生成、输入、迁移在原版启动器中操作。","Launcher opened: graphics, frame generation, inputs and migration are managed there."));
    }
    static bool ValidSubtitle(string path){
        string n=Path.GetFileName(path);
        return n.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||System.Text.RegularExpressions.Regex.IsMatch(n,@"\.zip\.\d{3}$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    void ChooseSubtitles(){
        using(var dlg=new OpenFileDialog{Title=T("选择字幕播放器 ZIP 或字幕数据库分卷","Choose a subtitle player ZIP or database volume"),Filter="ZIP / parts (*.zip;*.zip.???)|*.zip;*.zip.???|All files (*.*)|*.*",CheckFileExists=true,Multiselect=false}){
            if(dlg.ShowDialog(this)==DialogResult.OK)TrySubtitle(dlg.FileName);
        }
    }
    void TrySubtitle(string path){
        try{
            if(subtitleInstall!=null&&!subtitleInstall.HasExited){Speak(T("字幕正在校验或安装。","Subtitle import is already running."));return;}
            if(Process.GetProcessesByName("jaxe").Any(p=>{p.Dispose();return true;}))throw new InvalidOperationException(T("先退出 JAXE 游戏，再导入字幕。","Close the JAXE game before importing subtitles."));
            if(!ValidSubtitle(path)||!File.Exists(path))throw new IOException(T("请选择原始 ZIP 或字幕分卷。","Choose an original ZIP or volume."));
            string python=Path.Combine(Native,@"python\python.exe"), script=Path.Combine(Native,@"RadioSub\install_subtitles.py");
            if(!File.Exists(python)||!File.Exists(script))throw new IOException(T("字幕安装组件不全，请完整解压。","Subtitle tools are missing. Extract the full bundle."));
            Speak(T("正在校验：","Checking: ")+Path.GetFileName(path));
            var start=new ProcessStartInfo(python,"-B \""+script+"\" \""+path+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Native,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
            var proc=new Process{StartInfo=start,EnableRaisingEvents=true};
            proc.OutputDataReceived+=(o,e)=>{if(e.Data!=null)SubtitleLog(e.Data);};
            proc.ErrorDataReceived+=(o,e)=>{if(e.Data!=null)SubtitleLog(e.Data);};
            proc.Exited+=(o,e)=>{try{proc.WaitForExit();SubtitleLog(proc.ExitCode==0?T("导入程序结束。游戏内效果请启动后确认。","Import finished; verify the overlay in game."):T("未安装字幕，请查看上面的错误。","Subtitles not installed; see the error above."));}catch(InvalidOperationException){}};
            proc.Start();subtitleInstall=proc;proc.BeginOutputReadLine();proc.BeginErrorReadLine();
        }catch(Exception ex){Speak(ex.Message);}
    }
    void SubtitleLog(string message){
        if(IsDisposed||!IsHandleCreated)return;
        try{BeginInvoke(new Action(()=>Speak(message)));}catch(InvalidOperationException){}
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
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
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
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        if(Array.IndexOf(args,"--check")>=0){
            if(!Verify()||!File.Exists(Path.Combine(Root,"使用说明.txt"))||!ValidSubtitle("a.zip.001")||ValidSubtitle("a.exe"))return 2;
            using(var f=new JaxeToolbox()){
                if(f.grid.Controls.OfType<Button>().Count()!=18 || f.support.Text!="支持项目")return 3;
                f.en=true;f.Draw();if(f.grid.Controls.OfType<Button>().Count()!=18 || f.support.Text!="Support project")return 4;
            }
            return 0;
        }
        Application.Run(new JaxeToolbox());return 0;
    }
}
