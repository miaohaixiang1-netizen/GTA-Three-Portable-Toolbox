
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed partial class Toolbox : Form {
    readonly string root, home, py, ps;
    readonly List<Button> buttons = new List<Button>();
    readonly TextBox log = new TextBox();
    readonly Label status = new Label();
    readonly Panel actions = new Panel();
    bool busy, closingGame;
    int coopRunning;
    OwnedGameJob gameJob;
    Button languageButton;
    bool English;
    readonly bool IsD;
    string Family {get{return IsD?"DelusionFix":"LARP";}}
    internal Func<bool> OtherEditionBusy;
    internal Action<bool> SwitchLanguage;
    internal bool UnifiedWorking {get{return busy||gameJob!=null||System.Threading.Volatile.Read(ref coopRunning)>0;}}
    internal bool UnifiedEnglish {get{return English;}}
    internal void ResetVisualScroll(){if(IsHandleCreated)BeginInvoke((Action)(()=>{actions.AutoScrollPosition=Point.Empty;}));}
    internal void UnifiedGuide(){ShowGuide();}
    internal void UnifiedSupport(){using(var d=CreateSupportDialog())d.ShowDialog(TopLevelControl??this);}
    internal void UnifiedStart(bool alternate){Guard(()=>{if(IsD)OpenDelusion2();else Launch(alternate);});}
    internal string UnifiedLog {get{return log.Text;} set{log.Text=value;log.SelectionStart=log.TextLength;log.ScrollToCaret();}}
    string L(string zh,string en){return English?en:zh;}
    static bool ReadEnglish(string home){
        try{return File.ReadAllText(Path.Combine(home,"toolbox-language.txt")).Trim()=="en";}
        catch(IOException){return false;} catch(UnauthorizedAccessException){return false;}
    }
    static readonly string[] Required = {
        "start.ps1","migration.py","update_portable.py",
        "nvidia-shader-heap.ps1","options.ini","framegen-profile.ps1","input-profile.ps1", @"RadioSub\radio.py"
    };
    internal Toolbox(string dir,bool dEdition,bool? language=null) {
        IsD=dEdition; root=dir; home=dir; English=language??ReadEnglish(home);
        py=SharedPython(home,"python.exe");
        ps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");

        Text=Family+L(" · 便携工具箱"," · Portable Toolbox"); Font=new Font("Microsoft YaHei UI",10);
        StartPosition=FormStartPosition.CenterScreen; MinimumSize=new Size(780,735);
        Size=new Size(940,768); AutoScaleMode=AutoScaleMode.Font;
        BackColor=Bg; ForeColor=Ink; Icon=SystemIcons.Application;
        var top=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24,17,24,15),ColumnCount=1,RowCount=6};
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int h in new[]{92,45,0,24,125,23})
            top.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
        Controls.Add(top);
        var hero=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0,0,0,4),ColumnCount=2,RowCount=3};
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        hero.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,168));
        foreach(int h in new[]{21,43,24})hero.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        var eyebrow=Caption(Family.ToUpperInvariant()+"  /  WINDOWS",Accent,9,FontStyle.Bold);
        var head=Caption(L("便携工具箱","Portable Toolbox"),Ink,25,FontStyle.Bold);
        var sub=Caption(L("从启动游戏到迁移存档，一个窗口就够了。","Start the game or move saves and settings from one window."),Muted,10);
        hero.Controls.Add(eyebrow,0,0); hero.Controls.Add(head,0,1); hero.Controls.Add(sub,0,2);
        var badge=Caption(L(" NVIDIA  ·  便携版 "," NVIDIA · PORTABLE "),Accent,10,FontStyle.Bold);
        badge.BackColor=Color.FromArgb(231,237,238); badge.TextAlign=ContentAlignment.MiddleCenter;
        badge.Margin=new Padding(15,5,0,5); hero.Controls.Add(badge,1,1);
        languageButton=new Button{Text=English?"简体中文":"English",Dock=DockStyle.Fill,
            Margin=new Padding(15,2,0,1),Padding=new Padding(0),FlatStyle=FlatStyle.Flat,
            BackColor=Surface,ForeColor=Accent,Font=new Font("Microsoft YaHei UI",8)};
        languageButton.FlatAppearance.BorderColor=Color.FromArgb(56,76,88);
        languageButton.Click+=(s,e)=>{
            if(busy)return;
            try{ File.WriteAllText(Path.Combine(home,"toolbox-language.txt"),English?"zh-Hans":"en",Encoding.ASCII); }
            catch(IOException){} catch(UnauthorizedAccessException){}
            if(SwitchLanguage!=null) BeginInvoke((Action)(()=>SwitchLanguage(!English)));
        };
        hero.Controls.Add(languageButton,1,2);
        top.Controls.Add(hero,0,0);
        status.AutoEllipsis=true; status.Dock=DockStyle.Fill; status.TextAlign=ContentAlignment.MiddleLeft;
        status.Padding=new Padding(12,0,6,0); status.Margin=new Padding(0,3,0,5);
        status.BackColor=Surface; status.ForeColor=Muted;
        top.Controls.Add(status,0,1);
        actions.Dock=DockStyle.Fill; actions.AutoScroll=false; actions.Margin=new Padding(0); top.Controls.Add(actions,0,2);
        var grid=new TableLayoutPanel{Dock=DockStyle.Top,ColumnCount=3,RowCount=11,AutoSize=true,
            Margin=new Padding(0),GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
        for(int i=0;i<3;i++)grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        foreach(int h in new[]{28,61,28,61,61,28,61,61,61,28,61})grid.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        actions.Controls.Add(grid);
        Section(grid,0,L("01    基础设置","01    ESSENTIALS"));
        Section(grid,2,IsD?L("02    旧版控制与画面","02    LEGACY INPUT & DISPLAY"):L("02    控制与画面","02    INPUT & DISPLAY"));
        Section(grid,5,IsD?L("03    旧版文件与维护","03    LEGACY FILES & MAINTENANCE"):L("03    文件与维护","03    FILES & MAINTENANCE"));
        Section(grid,9,IsD?L("04    旧版联机","04    LEGACY CO-OP"):L("04    联机测试","04    CO-OP PREVIEW"));
        if(IsD)Add(grid,0,L("打开 Delusion 2.0\n新版原生启动器","Open Delusion 2.0\nNew native launcher"),OpenDelusion2);
        else Add(grid,0,L("启动 Series S\n推荐：6–12 GB 显存","Launch Series S\nSuggested: 6–12 GB VRAM"),()=>Launch(false));
        if(IsD)Add(grid,1,L("打开 2.0 文件夹","Open 2.0 folder"),()=>OpenDelusionSection("Setup",L("安装标为必需的运行库；超分与插帧组件按需安装。","Install the required runtimes; install graphics extras as needed.")));
        else Add(grid,1,L("启动 Series X\n推荐：16 GB 或以上","Launch Series X\nSuggested: 16 GB+ VRAM"),()=>Launch(true));
        if(IsD)Add(grid,2,L("预热线程数\n自动 / 手选","Preload CPU threads\nAuto / manual"),()=>PreloadThreadDialog.Show(this,Path.GetDirectoryName(Delusion2Exe()),English,Say));
        else Add(grid,2,L("设置游戏目录\n选择游戏本体文件夹","Set game folder\nChoose the game directory"),Configure);
        if(IsD)Add(grid,3,L("超分设置\nDLSS / FSR / 关闭","Super resolution\nDLSS / FSR / Off"),()=>OpenDelusionSection("Graphics",L("进入「画面 → 超分方式」，再选质量或性能档。","Go to Graphics → Upscaler and choose a quality preset.")));
        else Add(grid,3,L("键鼠 / 手柄\n游戏设置 / GTA5 / 自定义","Input mode\nGame settings / Presets"),InputMode);
        if(IsD)Add(grid,4,L("内置插帧\n游戏设置 / F10","Built-in frame generation\nGame settings / F10"),()=>OpenDelusionSection("Game settings",L("在「游戏设置」页选插帧方式和倍数（也可进游戏按 F10）。外部小黄鸭和内置插帧只开一种。","Adjust frame generation under Game settings, or press F10 in game. Use either built-in frame generation or LSFG.")));
        else Add(grid,4,L("帧生成设置\n方式 / 倍数","Frame generation\nMethod / multiplier"),FrameMode);
        if(IsD)Add(grid,5,L("帧生成设置\n方式 / MFG 3×","Frame generation\nMethod / MFG 3×"),DelusionLosslessMode);
        else Add(grid,5,L("NVIDIA 着色器堆\n可缓解部分闪退","NVIDIA shader heap\nMay reduce some crashes"),()=>DriverMenu());
        Add(grid,6,L("导出迁移包\n存档、设置与缓存","Export migration ZIP\nSaves, settings & cache"),Export);
        Add(grid,7,L("导入迁移包\n选择或拖入 ZIP","Import migration ZIP\nSelect or drop a ZIP"),()=>Choose(L("导入迁移包","Import migration ZIP"),L("ZIP 文件|*.zip","ZIP files|*.zip"),Import),Import);
        if(IsD)Add(grid,8,L("导入更新\n选择或拖入官方 2.x ZIP","Import update\nSelect or drop official 2.x ZIP"),()=>Choose(L("选择原版 Delusion 2.x ZIP","Choose the official Delusion 2.x ZIP"),"ZIP|*.zip",DelusionUpdate),DelusionUpdate);
        else Add(grid,8,L("更新 LARP\n选择或拖入同底包 EXE","Update LARP\nSelect or drop compatible EXE"),()=>Choose(L("选择已解压的 LARP EXE","Choose an extracted LARP EXE"),"LARP EXE|*.exe",Update),Update);
        Add(grid,9,L("字幕设置\n内置多库追踪","Subtitle settings\nBuilt-in recognizer"),()=>SharedAddon.OpenCaptionSettings(root));
        Add(grid,10,L("使用说明 / 字幕说明\n在工具箱内查看","Guide / Subtitles\nRead in the toolbox"),ShowGuide);
        Add(grid,11,L("补运行库 DLL\n选择或拖入原版 larp2.zip","Repair runtime DLLs\nSelect or drop original larp2.zip"),()=>Choose(L("选择原版 larp2.zip","Choose the original larp2.zip"),L("ZIP 文件|*.zip","ZIP files|*.zip"),RuntimeZip),RuntimeZip);
        Add(grid,12,L("打开当前组文件夹","Open this edition folder"),()=>Process.Start(new ProcessStartInfo(root){UseShellExecute=true}));
        Add(grid,13,TrainerLabel(),TrainerSettings);
        Add(grid,14,L("联机测试\n本机双开 / 局域网","Co-op preview\nSame PC / private LAN"),OpenCoopPreview);
        buttons[14].Name="CoopPreviewEntry";
        grid.SetColumnSpan(buttons[14],3);
        Add(grid,15,L("安装豪华版补丁\n一键安装 DLC 补丁","Install deluxe patch\nInstall DLC patch"),InstallDlc);
        Add(grid,17,L("预热线程数\n自动 / 手选","Preload CPU threads\nAuto / manual"),()=>PreloadThreadDialog.Show(this,home,English,Say));
        Add(grid,16,L("超分设置\n方式 / 画质","Super resolution\nMethod / quality"),SuperResolution);

        if(!IsD){buttons[0].Visible=false;buttons[1].Visible=false;grid.SetColumn(buttons[2],0);}
        if(IsD){
            buttons[1].Text=L("补运行库\n新版 Setup","Runtime DLLs\nNew Setup");
            LayoutDelusion2(grid);buttons[0].Visible=false;grid.SetColumn(buttons[1],0);grid.SetColumn(buttons[2],1);
        }
        ReflowActions(grid);
        top.Controls.Add(Caption(L("操作记录","Operation log"),Ink,10,FontStyle.Bold),0,3);
        log.Dock=DockStyle.Fill; log.Multiline=true; log.ReadOnly=true; log.ScrollBars=ScrollBars.Vertical;
        log.Font=new Font("Microsoft YaHei UI",9); log.BackColor=Color.White;
        log.ForeColor=Ink; log.BorderStyle=BorderStyle.FixedSingle; log.Margin=new Padding(0,1,0,3);
        top.Controls.Add(log,0,4);
        var footer=Caption(L("离线工具箱   ·   不自动更新   ·   导入前会备份旧档","Offline toolbox  ·  No auto-updates  ·  Existing data backed up before import"),Muted,9);
        footer.AutoEllipsis=true;
        var bottom=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),ColumnCount=2,RowCount=1};
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        supportLink=new LinkLabel{Name="SupportProject",Text=L("支持项目","Support project"),AutoSize=true,Dock=DockStyle.Fill,
            TextAlign=ContentAlignment.MiddleRight,Margin=new Padding(12,0,0,0),Font=footer.Font,
            LinkColor=Muted,ActiveLinkColor=Accent,VisitedLinkColor=Muted,LinkBehavior=LinkBehavior.HoverUnderline,TabStop=true};
        supportLink.LinkClicked+=(s,e)=>{using(var d=CreateSupportDialog())d.ShowDialog(TopLevelControl??this);};
        bottom.Controls.Add(footer,0,0);
        bottom.Controls.Add(supportLink,1,0);supportLink.Visible=false;
        top.Controls.Add(bottom,0,5);
        FormClosing+=(s,e)=>{
            if(gameJob!=null) {
                closingGame=true;
                gameJob.Dispose();
                return;
            }
            if(busy){e.Cancel=true; Say(L("有任务尚未完成，请等任务结束。","A task is still running. Please wait for it to finish."));}
        };
        RefreshStatus(); Say(L("准备就绪。请选择上方功能。","Ready. Choose an action above."));
    }

    void LayoutDelusion2(TableLayoutPanel grid){
        var active=new[]{0,1,2,3,4,5,6,7,8,9,10,12,13,14,15};
        grid.SuspendLayout();
        var oldControls=grid.Controls.Cast<Control>().ToArray();
        grid.Controls.Clear();
        foreach(var old in oldControls)if(!(old is Button))old.Dispose();
        foreach(int k in active){grid.SetColumnSpan(buttons[k],1);grid.SetRowSpan(buttons[k],1);}
        grid.RowStyles.Clear();
        grid.RowCount=10;
        foreach(int h in new[]{28,61,28,61,28,61,61,61,28,61})
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        Section(grid,0,L("01    启动与运行库","01    LAUNCH & RUNTIMES"));
        Section(grid,2,L("02    超分与插帧","02    UPSCALING & FRAME GEN"));
        Section(grid,4,L("03    文件与字幕","03    FILES & SUBTITLES"));
        Section(grid,8,L("04    联机测试","04    CO-OP PREVIEW"));
        for(int j=0;j<3;j++){
            grid.Controls.Add(buttons[j],j,1);
            grid.Controls.Add(buttons[j+3],j,3);
            grid.Controls.Add(buttons[j+6],j,5);
        }
        grid.Controls.Add(buttons[9],0,6);
        grid.Controls.Add(buttons[10],1,6);
        grid.Controls.Add(buttons[12],2,6);
        buttons[15].Text=L("豪华版内容\n启用 / 关闭","Deluxe content\nEnable / Disable");grid.Controls.Add(buttons[15],0,7);
        buttons[13].Text=TrainerLabel();grid.Controls.Add(buttons[13],1,7);
        grid.Controls.Add(buttons[14],0,9);
        grid.SetColumnSpan(buttons[14],3);
        foreach(int k in Enumerable.Range(0,buttons.Count).Except(active)) buttons[k].Dispose();
        grid.ResumeLayout(true);
        // Keep the indexed list for shared handlers; only enabled controls are updated while a task runs.
    }
    void ReflowActions(TableLayoutPanel grid){
        var old=grid.Controls.Cast<Control>().Where(x=>!(x is Button)).ToArray();
        grid.SuspendLayout();grid.Controls.Clear();foreach(var c in old)c.Dispose();
        grid.ColumnStyles.Clear();grid.ColumnCount=1;grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.RowStyles.Clear();
        int[][] groups=IsD?new[]{new[]{1,2},new[]{3,4,5},new[]{15,13},new[]{6,7,9},new[]{8,12},new[]{14}}:
            new[]{new[]{2,16},new[]{3,4,17,5},new[]{15,13},new[]{6,7,9},new[]{8,11,12},new[]{14}};
        string[] titles={L("01   基础设置","01   ESSENTIALS"),L("02   控制、画面与插帧","02   INPUT / DISPLAY / FG"),L("03   修改器与 DLC","03   TRAINER & DLC"),L("04   存档与字幕","04   SAVES & SUBTITLES"),L("05   文件管理与更新","05   FILES & UPDATES"),L("06   联机测试","06   CO-OP")};
        int row=0;grid.RowCount=groups.Length*2;
        for(int k=0;k<groups.Length;k++){
            var entries=groups[k].Select(i=>buttons[i]).ToList();
            if(k==1){entries.Add(SharedAddon.Open033Button(English,Say));entries.Add(BundlePrune.ButtonFor(4,English));entries.Add(BundlePrune.ButtonFor(5,English));}
            if(k==4)entries.Add(BundlePrune.ButtonFor(IsD?1:0,English));
            if(k==3)entries.Add(SharedAddon.PoliceImportButton(root,English,Say));
            foreach(var b in entries)b.Font=new Font("Microsoft YaHei UI",10,FontStyle.Regular);
            CategoryList.Add(grid,ref row,titles[k],entries,Font,k==0);
        }
        grid.ResumeLayout(true);
    }
    LinkLabel supportLink;
    const string SupportUrl="https://github.com/miaohaixiang1-netizen/LARP-Portable";
    Form CreateSupportDialog(){
        var d=new Form{Name="SupportProjectDialog",Text=L("支持项目","Support project"),ClientSize=new Size(480,240),
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
            MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,Font=Font,AutoScaleMode=AutoScaleMode.Font,BackColor=Bg,ForeColor=Ink};
        var pane=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=1,RowCount=5};
        pane.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
        pane.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        pane.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
        pane.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
        pane.Controls.Add(Caption(L("支持项目","Support project"),Ink,14,FontStyle.Bold),0,0);
        pane.Controls.Add(Caption(L("工具箱始终免费。不想花钱也没关系，在 GitHub 给项目点颗星，也是一份支持。",
            "The toolbox stays free. If you'd rather not spend money, a GitHub star is a lovely way to support it."),Muted,10),0,1);
        var star=new LinkLabel{Name="GitHubStar",Text=L("在 GitHub 点颗星","Star on GitHub"),Tag=SupportUrl,Dock=DockStyle.Fill,
            Margin=new Padding(0),TextAlign=ContentAlignment.MiddleLeft,LinkColor=Color.FromArgb(35,100,150),ActiveLinkColor=Ink,VisitedLinkColor=Color.FromArgb(35,100,150),TabStop=true};
        star.LinkClicked+=(s,e)=>{
            try{Process.Start(new ProcessStartInfo(SupportUrl){UseShellExecute=true});}
            catch(Exception){MessageBox.Show(d,L("未能打开浏览器。可手动访问：\n","Couldn't open your browser. You can visit:\n")+SupportUrl,d.Text,MessageBoxButtons.OK,MessageBoxIcon.Information);}
        };
        pane.Controls.Add(star,0,2);
        pane.RowStyles.Insert(3,new RowStyle(SizeType.Absolute,30));

        var page=new LinkLabel{Name="SupportHtml",Text=L("打开支持页","Open support page"),Dock=DockStyle.Fill,Margin=new Padding(0),
            TextAlign=ContentAlignment.MiddleLeft,LinkColor=Muted,ActiveLinkColor=Accent,VisitedLinkColor=Muted,TabStop=true};
        page.LinkClicked+=(s,e)=>{
            var path=Path.Combine(home,"support.html");
            if(!File.Exists(path)){
                MessageBox.Show(d,L("缺少随包附带的支持页，请完整解压便携包。","The bundled support page is missing. Extract the full portable package."),d.Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }
            try{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
            catch(Exception){MessageBox.Show(d,L("未能打开 HTML，请在浏览器中打开：\n","Could not open the HTML file. Open it in your browser:\n")+path,d.Text,MessageBoxButtons.OK,MessageBoxIcon.Information);}
        };
        pane.Controls.Add(page,0,3);
        var close=new Button{Text=L("关闭","Close"),Anchor=AnchorStyles.Right,Width=88,Height=30,DialogResult=DialogResult.Cancel};
        pane.Controls.Add(close,0,4);d.Controls.Add(pane);d.CancelButton=close;d.ActiveControl=close;
        return d;
    }

    static readonly Color Bg=Color.FromArgb(245,247,249), Surface=Color.White,
        Ink=Color.FromArgb(36,47,55), Muted=Color.FromArgb(101,113,120), Accent=Color.FromArgb(224,201,153);
    static Label Caption(string value,Color color,float size,FontStyle style=FontStyle.Regular){
        return new Label{Text=value,Font=new Font("Microsoft YaHei UI",size,style),ForeColor=color,
            Dock=DockStyle.Fill,Margin=new Padding(0),TextAlign=ContentAlignment.MiddleLeft};
    }
    static void Section(TableLayoutPanel grid,int row,string value){
        var section=Caption(value,Accent,10,FontStyle.Bold);
        section.Margin=new Padding(2,3,0,0);
        grid.Controls.Add(section,0,row); grid.SetColumnSpan(section,3);
    }

    static string Quote(string a) {
        var b=new StringBuilder("\""); int slashes=0;
        foreach(char c in a) {
            if(c=='\\'){slashes++;continue;}
            if(c=='"') b.Append('\\',slashes*2+1);
            else b.Append('\\',slashes);
            slashes=0;b.Append(c);
        }
        b.Append('\\',slashes*2); return b.Append('"').ToString();
    }
    static string Args(string[] values){return String.Join(" ",Array.ConvertAll(values,Quote));}
    string FileIn(string name){return Path.Combine(home,name);}
    string GameDir() {var p=FileIn("game-dir.txt");return File.Exists(p)?File.ReadAllText(p).Trim():"";}
    bool GameReady(){var d=GameDir();return d.Length>0&&File.Exists(Path.Combine(d,"game_scarlett_master.exe"));}
    void RefreshStatus(){
        if(IsD){status.Text=L("Delusion 2.0 · 游戏目录、画面、存档在新版启动器内设置","Delusion 2.0 · Set game folder, graphics and saves in the launcher");return;}
        string current=GameReady()?GameDir():L("未设置或路径无效","Not set or invalid path");
        status.Text=(IsD?L("旧版游戏目录  /  ","Legacy game folder  /  "):L("游戏目录  /  ","Game folder  /  "))+current+L("      |      输入  /  ","      |      Input  /  ")+InputLabel();
    }
    string ReadProfile(string fn){var p=FileIn(fn);return File.Exists(p)?File.ReadAllText(p).Trim():"";}
    void Add(TableLayoutPanel panel,int n,string title,Action click,Action<string> drop=null,TableLayoutPanel footer=null){
        bool primary=n==0;
        var b=new Button{Text=title,Dock=DockStyle.Fill,Margin=new Padding(2,4,7,5),
            Cursor=Cursors.Hand,UseVisualStyleBackColor=false,FlatStyle=FlatStyle.Flat,
            BackColor=Bg,ForeColor=Ink,
            TextAlign=ContentAlignment.MiddleLeft,
            Padding=new Padding(11,0,0,0),
            Font=new Font("Microsoft YaHei UI",English?9:10,primary?FontStyle.Bold:FontStyle.Regular)};
        b.FlatAppearance.BorderSize=0;
        b.FlatAppearance.MouseOverBackColor=Color.FromArgb(225,233,237);
        b.FlatAppearance.MouseDownBackColor=Color.FromArgb(210,222,225);
        b.Click+=(s,e)=>Guard(click);
        if(drop!=null) {
            b.AllowDrop=true;
            b.DragEnter+=(s,e)=>{if(!busy&&e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
            b.DragDrop+=(s,e)=>Guard(()=>{
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files==null||files.Length!=1)throw new ArgumentException(L("一次只能拖入一个文件。","Drop one file at a time."));
                drop(files[0]);
            });
        }
        int row=n<3?1:n<6?3:n<9?6:n<12?7:n<14?8:n==14?10:(n==16||n==17)?4:8;
        panel.Controls.Add(b,n==14||n==16?0:n%3,row); buttons.Add(b);
    }
    void Say(string s){if(!IsDisposed)log.AppendText(s+Environment.NewLine);}
    void Post(string s){if(IsHandleCreated&&!IsDisposed)try{BeginInvoke((Action)(()=>Say(s)));}catch(InvalidOperationException){}}
    void Guard(Action a){
        if(busy)return;
        if(OtherEditionBusy!=null&&OtherEditionBusy()){
            Say(L("另一组正在运行游戏或维护任务。可以切换查看，但请先结束那边的任务。","Another edition is busy. You can switch views, but finish that operation first."));
            return;
        }
        try{a();}catch(Exception ex){Say(L("未完成：","Not completed: ")+ex.Message);}
    }

    sealed class CoopFields {
        public bool Lan, Host;
        public string Bind, Peer, Key;
    }
    static string NewCoopKey(){
        byte[] value=new byte[32];
        using(var rng=System.Security.Cryptography.RandomNumberGenerator.Create())rng.GetBytes(value);
        return BitConverter.ToString(value).Replace("-","").ToLowerInvariant();
    }
    static bool PrivateCoopAddress(string value){
        System.Net.IPAddress ip;
        if(!System.Text.RegularExpressions.Regex.IsMatch(value,@"^(?:[0-9]{1,3}\.){3}[0-9]{1,3}$") ||
           !System.Net.IPAddress.TryParse(value,out ip) || ip.ToString()!=value)return false;
        var b=ip.GetAddressBytes();
        return b.Length==4&&(b[0]==10||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&b[1]==168);
    }
    ComboBox CoopChoice(params string[] values){
        var field=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,
            BackColor=Surface,ForeColor=Ink,FlatStyle=FlatStyle.Flat,Margin=new Padding(0,5,0,5)};
        field.Items.AddRange(values);field.SelectedIndex=0;return field;
    }
    TextBox CoopText(){return new TextBox{Dock=DockStyle.Fill,BackColor=Surface,ForeColor=Ink,
        BorderStyle=BorderStyle.FixedSingle,Margin=new Padding(0,6,0,4)};}
    Button CoopButton(string text,bool primary){
        var b=new Button{Text=text,AutoSize=true,MinimumSize=new Size(100,32),Font=Font,
            FlatStyle=FlatStyle.Flat,BackColor=primary?Accent:Surface,ForeColor=primary?Bg:Ink,
            UseVisualStyleBackColor=false,Margin=new Padding(8,2,0,2)};
        b.FlatAppearance.BorderColor=primary?Accent:Color.FromArgb(66,84,95);return b;
    }
    Form MakeCoopDialog(CoopFields args){
        var d=new Form{Name="CoopDialog",Text=L("联机测试","Co-op preview"),Font=Font,BackColor=Bg,ForeColor=Ink,
            StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,
            MinimizeBox=false,ShowInTaskbar=false,ClientSize=new Size(560,392),AutoScaleMode=AutoScaleMode.Font};
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=9,Padding=new Padding(24,15,24,13)};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,145));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(var height in new[]{39,50,37,37,37,37,37,38,38})grid.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
        d.Controls.Add(grid);
        var title=Caption(L("联机测试","Co-op preview"),Accent,18,FontStyle.Bold);
        grid.Controls.Add(title,0,0);grid.SetColumnSpan(title,2);
        var help=Caption("",Muted,9);grid.Controls.Add(help,0,1);grid.SetColumnSpan(help,2);
        var mode=CoopChoice(L("本机双开","Same computer"),L("局域网 · 两台电脑","Private LAN · Two PCs"));
        mode.Name="CoopMode";
        var role=CoopChoice(L("创建房间 · 主机","Create room · Host"),L("加入房间 · 客机","Join room · Guest"));
        var own=CoopText(); own.Name="CoopBind";
        var peer=CoopText(); peer.Name="CoopPeer";
        var key=CoopText(); key.Name="CoopKey";
        string room=NewCoopKey();
        string[] labels={L("连接方式","Connection"),L("角色","Role"),L("本机 IPv4","This PC IPv4"),L("对方 IPv4","Peer IPv4"),L("房间码","Room key")};
        Control[] fields={mode,role,own,peer,key};
        for(int i=0;i<fields.Length;i++){
            var label=Caption(labels[i],Ink,10);label.TextAlign=ContentAlignment.MiddleLeft;
            grid.Controls.Add(label,0,i+2);grid.Controls.Add(fields[i],1,i+2);
        }
        var status=Caption("",Muted,9);grid.Controls.Add(status,0,7);grid.SetColumnSpan(status,2);
        var buttonsRow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Margin=new Padding(0)};
        var start=CoopButton(L("启动测试","Start preview"),true);
        var cancel=CoopButton(L("取消","Cancel"),false);cancel.DialogResult=DialogResult.Cancel;
        var copy=CoopButton(L("复制房间码","Copy room key"),false);
        buttonsRow.Controls.Add(start);buttonsRow.Controls.Add(cancel);buttonsRow.Controls.Add(copy);
        grid.Controls.Add(buttonsRow,0,8);grid.SetColumnSpan(buttonsRow,2);
        Action update=()=>{
            bool lan=mode.SelectedIndex==1, host=role.SelectedIndex==0;
            own.Enabled=peer.Enabled=key.Enabled=lan;
            copy.Visible=lan&&host;
            key.ReadOnly=host;
            key.UseSystemPasswordChar=!host;
            key.Text=host&&lan?room:"";
            help.Text=lan?L("两台电脑接同一可信局域网，分别填写本机和对方的 IPv4。房间码只发给一起测的人。",
                "Use the same trusted private LAN. Enter both IPv4 addresses and share the room key only with your tester."):
                L("只在这台电脑上跑两端。先创建房间，再从另一窗口选择加入。","Loopback only. Create the room, then open this menu again to join.");
            status.Text=L("测试存档与单机分开；不会自动修改防火墙。","Separate test saves. Windows Firewall is not changed automatically.");
        };
        mode.SelectedIndexChanged+=(s,e)=>update();
        role.SelectedIndexChanged+=(s,e)=>update();
        copy.Click+=(s,e)=>{try{Clipboard.SetText(room);status.Text=L("已复制，仅私发给测试同伴。","Copied. Share it privately.");}catch(System.Runtime.InteropServices.ExternalException){status.Text=L("剪贴板正忙，可手动复制。","Clipboard busy; copy the text manually.");}};
        start.Click+=(s,e)=>{
            args.Lan=mode.SelectedIndex==1;args.Host=role.SelectedIndex==0;
            args.Bind=own.Text.Trim();args.Peer=peer.Text.Trim();args.Key=key.Text.Trim();
            if(args.Lan&&(!PrivateCoopAddress(args.Bind)||!PrivateCoopAddress(args.Peer)||args.Bind==args.Peer)){
                status.Text=L("请填写两个不同的内网 IPv4 地址。","Enter two distinct private IPv4 addresses.");return;
            }
            if(args.Lan&&!System.Text.RegularExpressions.Regex.IsMatch(args.Key,@"^[0-9a-fA-F]{64}$")){
                status.Text=L("请输入主机发来的完整房间码。","Enter the complete room key from the host.");return;
            }
            d.DialogResult=DialogResult.OK;
        };
        d.AcceptButton=start;d.CancelButton=cancel;
        update();
        return d;
    }
    bool LLegacyBasePresent(){
        var path=FileIn(@"bin\larp.exe");
        if(!File.Exists(path))return false;
        using(var algo=System.Security.Cryptography.SHA256.Create())using(var f=File.OpenRead(path))
            return BitConverter.ToString(algo.ComputeHash(f)).Replace("-","")=="62D78FE11DD3AE0D8DA685DF95B7F5A0FDC28BA5F061DB7185BB47F948FA77AC";
    }
    void OpenCoopPreview(){
        if(!IsD&&!LLegacyBasePresent()){
            Say(L("L 组旧联机只配套 1.2.6-rc.1，当前主引擎不匹配。单机不受影响。","The LARP co-op preview needs its matching 1.2.6-rc.1 base. Single player is unaffected."));
            return;
        }
        string coopBin=IsD?Path.Combine(home,DelusionFolder,"bin"):FileIn("bin");
        string runner=Path.Combine(coopBin,"coop-local.ps1");
        if(!File.Exists(runner)||!File.Exists(Path.Combine(coopBin,"larp-coop-local.exe"))){
            Say(IsD?L("Delusion 2.0 联机程序还未就绪。单机可以正常启动。","Delusion 2.0 co-op is not ready. Single-player is unaffected."):L("本组还没有完整的联机测试文件。普通启动不受影响。","This edition does not have the complete co-op preview files. Normal launch is unaffected."));
            return;
        }
        var fields=new CoopFields();
        using(var d=MakeCoopDialog(fields)){if(d.ShowDialog(TopLevelControl??this)!=DialogResult.OK)return;}
        if(fields.Lan&&!File.Exists(Path.Combine(coopBin,"coop_lan.py"))){
            Say(L("本组缺少局域网组件。","This edition is missing the LAN component."));return;
        }
        var values=new List<string>{"-NoProfile","-ExecutionPolicy","RemoteSigned","-File",runner,"-Role",fields.Host?"host":"guest"};
        if(fields.Lan)values.AddRange(new[]{"-Lan","-LocalAddress",fields.Bind,"-PeerAddress",fields.Peer});
        var process=new Process{StartInfo=new ProcessStartInfo(ps,Args(values.ToArray())){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=home,
            RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true,
            StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8},EnableRaisingEvents=false};
        process.ErrorDataReceived+=(s,e)=>{if(!String.IsNullOrWhiteSpace(e.Data))Post(e.Data);};
        process.OutputDataReceived+=(s,e)=>{if(!String.IsNullOrWhiteSpace(e.Data))Post(e.Data);};
        process.Exited+=(s,e)=>{
            System.Threading.ThreadPool.QueueUserWorkItem(_=>{
                try{process.WaitForExit();Post(L("联机测试已结束，退出码：","Co-op preview exited with code: ")+process.ExitCode);}
                catch(InvalidOperationException){}
                finally{System.Threading.Interlocked.Decrement(ref coopRunning);process.Dispose();}
            });
        };
        if(!process.Start()){process.Dispose();throw new IOException(L("未能启动联机测试。","Could not start preview."));}
        System.Threading.Interlocked.Increment(ref coopRunning);
        process.BeginErrorReadLine();process.BeginOutputReadLine();process.EnableRaisingEvents=true;
        if(fields.Lan)process.StandardInput.WriteLine(fields.Key);
        process.StandardInput.Close();
        Say(fields.Lan?L("已启动局域网测试，等待双机连接。","LAN preview started. Waiting for the other PC."):L("已启动本机联机测试。","Local co-op preview started."));
    }

    bool Confirm(string s){return MessageBox.Show(this,s,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
    void Configure(){
        using(var d=new FolderBrowserDialog{Description=L("选择含 game_scarlett_master.exe 的游戏文件夹","Choose the game folder containing game_scarlett_master.exe"),ShowNewFolderButton=false}) {
            if(d.ShowDialog(TopLevelControl??this)!=DialogResult.OK)return;
            var p=Path.GetFullPath(d.SelectedPath);
            if(!File.Exists(Path.Combine(p,"game_scarlett_master.exe")))throw new IOException(L("所选目录没有 game_scarlett_master.exe。","The selected folder does not contain game_scarlett_master.exe."));
            ReplaceText("game-dir.txt",p,new UTF8Encoding(true)); RefreshStatus(); Say(L("已保存游戏目录。","Game folder saved."));
        }
    }
    void ReplaceText(string name,string value,Encoding enc){
        var p=FileIn(name);var t=p+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(t,value+Environment.NewLine,enc);
            if(File.Exists(p))File.Replace(t,p,null);else File.Move(t,p);
        }finally {if(File.Exists(t))File.Delete(t);}
    }
    void PickMode(string title,string file,string[] names,string[] keys,bool externalFrameGen=false){
        using(var d=new Form{Text=title,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(430,130),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=Font,BackColor=Bg,ForeColor=Ink}){
            var c=new ComboBox{Left=16,Top=18,Width=396,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink,FlatStyle=FlatStyle.Flat};
            c.Items.AddRange(names);c.SelectedIndex=Math.Max(0,Array.IndexOf(keys,ReadProfile(file)));
            var ok=new Button{Text=L("保存","Save"),DialogResult=DialogResult.OK,Left=234,Top=70,Width=86};
            var cancel=new Button{Text=L("取消","Cancel"),DialogResult=DialogResult.Cancel,Left=326,Top=70,Width=86};
            d.Controls.AddRange(new Control[]{c,ok,cancel});d.AcceptButton=ok;d.CancelButton=cancel;
            if(externalFrameGen){
                d.ClientSize=new Size(430,195);
                d.Controls.Add(new Label{Left=15,Top=108,Width=400,Height=33,Text=L(
                    "首次需安装官方小黄鸭。选外部插帧会关掉内置插帧。",
                    "Lossless Scaling is separate. Selecting LSFG turns off built-in frame generation.")});
                var open=new Button{Text=L("直接打开小黄鸭","Open Lossless Scaling"),Left=16,Top=148,Width=165};
                var store=new Button{Text=L("Steam 官方页面","Steam store page"),Left=188,Top=148,Width=155};
                open.Click+=(sender,args)=>OpenLosslessScaling(false);
                store.Click+=(sender,args)=>OpenLosslessScaling(true);
                d.Controls.AddRange(new Control[]{open,store});
            }
            if(d.ShowDialog(TopLevelControl??this)==DialogResult.OK) {
                ReplaceText(file,keys[c.SelectedIndex],Encoding.ASCII);
                RefreshStatus();Say(L("已保存：","Saved: ")+c.SelectedItem+L("。下次启动生效。",". Takes effect on next launch."));
            }
        }
    }


    static string SharedPython(string dir,string app){
        var local=Path.Combine(dir,"python",app);
        if(File.Exists(local))return local;
        var parent=Directory.GetParent(dir);
        return parent==null?local:Path.Combine(parent.FullName,"统一工具箱源码","共享组件","python",app);
    }
    void SuperResolution(){
        var method=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Left=20,Top=44,Width=410};
        var quality=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Left=20,Top=82,Width=410};
        string[] values={"","off","dlss","fsr"};
        string[] scales={"1.0","0.77","0.666667","0.58","0.50","0.333333"};
        method.Items.AddRange(new object[]{L("使用游戏 F10 设置","Use game F10 settings"),L("游戏原生超分","Game upscaler"),"NVIDIA DLSS","AMD FSR"});
        quality.Items.AddRange(new object[]{L("原始比例 / 抗锯齿","Native / AA"),L("超高质量","Ultra quality"),L("质量","Quality"),L("平衡","Balanced"),L("性能","Performance"),L("超级性能","Ultra performance")});
        var file=FileIn("super-resolution.txt");
        var prior=File.Exists(file)?File.ReadAllText(file).Trim().Split(','):new string[0];
        method.SelectedIndex=prior.Length==2?Math.Max(0,Array.IndexOf(values,prior[0])):0;
        var q=prior.Length==2?Array.IndexOf(scales,prior[1]):-1;
        quality.SelectedIndex=q>=0?q:2;
        quality.Enabled=method.SelectedIndex>=2;
        method.SelectedIndexChanged+=(a,b)=>quality.Enabled=method.SelectedIndex>=2;
        using(var d=new Form{Text=L("超分设置","Super resolution"),Width=476,Height=230,StartPosition=FormStartPosition.CenterParent,Font=Font,BackColor=Bg,ForeColor=Ink}){
            var save=new Button{Text=L("保存","Save"),Left=329,Top=133,Width=101,Height=35,DialogResult=DialogResult.OK};
            d.AcceptButton=save;
            d.Controls.AddRange(new Control[]{new Label{Text=L("不会更改插帧；超分需硬件及运行库支持。","Does not change frame generation. Check hardware and runtime support."),Left=20,Top=15,AutoSize=true},method,quality,save});
            if(d.ShowDialog(this)==DialogResult.OK){
                File.WriteAllText(file,values[method.SelectedIndex]+","+scales[quality.SelectedIndex],Encoding.ASCII);
                Say(L("超分设置已保存，下次启动生效。","Super resolution saved for the next launch."));
            }
        }
    }

    void FrameMode(){
        using(var d=new Form{Text=L("帧生成设置","Frame generation"),StartPosition=FormStartPosition.CenterParent,
            ClientSize=new Size(500,258),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
            Font=Font,BackColor=Bg,ForeColor=Ink}){
            var methodLabel=new Label{Text=L("插帧方式","Method"),Left=20,Top=22,Width=115,Height=28};
            var method=new ComboBox{Left=140,Top=18,Width=334,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            bool hasLS=SharedAddon.HasBundledLossless(home);
            var modes=new List<object>{L("使用游戏 F10 设置","Use game F10 settings"),L("关闭插帧","Frame generation off"),"DLSS","FSR","MVFG",L("小黄鸭 LSFG（外部）","Lossless Scaling LSFG (external)")};
            if(!IsD){modes.Add(L("Intel XeSS FG（旧独立引擎）","Intel XeSS FG (legacy engine)"));modes.Add("NVIDIA Streamline · DLSS FG");}
            int[] ids=BundlePrune.ChoiceIds(modes.Count,5,5,hasLS);
            method.Items.AddRange(ids.Select(i=>modes[i]).ToArray());
            var ratioLabel=new Label{Text=L("插帧倍数","Multiplier"),Left=20,Top=66,Width=115,Height=28};
            var ratio=new ComboBox{Left=140,Top=62,Width=334,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            var hint=new Label{Left=20,Top=105,Width=455,Height=64,ForeColor=Muted};
            var open=new Button{Text=L("打开小黄鸭","Open Lossless Scaling"),Left=20,Top=187,Width=170,Height=34};
            var save=new Button{Text=L("保存","Save"),Left=284,Top=187,Width=90,Height=34,DialogResult=DialogResult.OK};
            var cancel=new Button{Text=L("取消","Cancel"),Left=384,Top=187,Width=90,Height=34,DialogResult=DialogResult.Cancel};
            bool legacyXe=!IsD&&LLegacyBasePresent();
            string current=ReadProfile("framegen-profile.txt");
            int m=current=="off"?1:current.StartsWith("dlss")?2:current.StartsWith("fsr")?3:current.StartsWith("mvfg")?4:current.StartsWith("lsfg")?5:!IsD&&current.StartsWith("xefg")?6:!IsD&&current.StartsWith("streamline")?7:0;
            method.SelectedIndexChanged+=(sender,args)=>{
                ratio.Items.Clear();if(method.SelectedIndex<0)return;int selected=ids[method.SelectedIndex];
                if(!IsD&&(selected==2||selected==4))ratio.Items.AddRange(new object[]{"2×","3×","4×","5×","6×"});
                else if(IsD&&(selected==2||selected==3))ratio.Items.Add("2×");
                else if(selected==3||selected==4||selected==5||selected==6||selected==7)ratio.Items.AddRange(new object[]{"2×","3×","4×"});
                else ratio.Items.Add(L("由游戏决定","Controlled by game"));
                ratio.SelectedIndex=0;ratio.Enabled=ratio.Items.Count>1;
                open.Enabled=selected==5;
                hint.Text=selected==5?L("选择后自动关闭游戏内插帧。不支持与游戏内插帧叠加。","Disables internal frame generation; do not stack the two."):
                    L("下次启动生效。实际支持取决于显卡、驱动和所选方式。","Applies at next launch. Actual support depends on GPU, driver and method.");
                if(selected==6)hint.Text=L("XeSS 插帧配 FSR 超分；下次启动生效。实际倍数请看游戏日志；非 Intel 最高 2×。","XeSS FG with FSR upscaling, next launch. Check the runtime multiplier in the log; non-Intel is capped at 2x.");
                if(selected==6&&!legacyXe)hint.Text=L("此旧 XeSS 组件只接受 1.2.6-rc.1。当前主引擎不匹配，请选择其他方式。","This legacy XeSS add-on requires 1.2.6-rc.1; choose another method for the current engine.");
                save.Enabled=selected!=6||legacyXe;
            };
            open.Click+=(sender,args)=>{try{OpenBundledLossless(ratio.SelectedIndex+2);}catch(Exception ex){MessageBox.Show(d,ex.Message,L("无法打开小黄鸭","Cannot open Lossless Scaling"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
            method.SelectedIndex=Math.Max(0,Array.IndexOf(ids,m));
            if(ids[method.SelectedIndex]>=2 && current.Length>0){
                int multiplier=current[current.Length-1]-'0';
                int index=multiplier-2;
                if(index>=0 && index<ratio.Items.Count)ratio.SelectedIndex=index;
            }
            d.Controls.AddRange(new Control[]{methodLabel,method,ratioLabel,ratio,hint,save,cancel});if(hasLS)d.Controls.Add(open);else open.Dispose();d.AcceptButton=save;d.CancelButton=cancel;
            if(d.ShowDialog(TopLevelControl??this)!=DialogResult.OK)return;
            string value=FrameProfileValue(ids[method.SelectedIndex],ratio.SelectedIndex);
            ReplaceText("framegen-profile.txt",value,Encoding.ASCII);
            Say(L("帧生成设置已保存，下次启动生效。","Frame generation settings saved for next launch."));
        }
    }
    string FrameProfileValue(int method,int ratio){
        if(IsD && ((method==2||method==3)&&ratio!=0 || method==4&&ratio>2)) throw new ArgumentOutOfRangeException("ratio");
        switch(method){
            case 0:return "default"; case 1:return "off";
            case 2:if(ratio<0||ratio>4)throw new ArgumentOutOfRangeException("ratio");return "dlss"+(ratio+2);
            case 3:if(ratio<0||ratio>2)throw new ArgumentOutOfRangeException("ratio");return "fsr"+(ratio+2);
            case 4:if(ratio<0||ratio>4)throw new ArgumentOutOfRangeException("ratio");return "mvfg"+(ratio+2);
            case 5:if(ratio<0||ratio>2)throw new ArgumentOutOfRangeException("ratio");return "lsfg"+(ratio+2);
            case 6:if(IsD||ratio<0||ratio>2)throw new ArgumentOutOfRangeException("ratio");return "xefg"+(ratio+2); case 7:if(IsD||ratio<0||ratio>2)throw new ArgumentOutOfRangeException("ratio");return "streamline"+(ratio+2); default:throw new ArgumentOutOfRangeException("method");
        }
    }
    static void SetLsNode(System.Xml.XmlElement parent,string name,string value){
        var e=parent[name];if(e==null){e=parent.OwnerDocument.CreateElement(name);parent.AppendChild(e);}e.InnerText=value;
    }
    internal static bool PrepareLosslessProfile(string file,string game,int multiplier,bool write){
        if(multiplier<2||multiplier>4)throw new ArgumentOutOfRangeException("multiplier");
        var doc=new System.Xml.XmlDocument();doc.PreserveWhitespace=false;
        if(File.Exists(file))doc.Load(file);else doc.LoadXml("<Settings><GameProfiles><Profile><Title>Default</Title></Profile></GameProfiles></Settings>");
        var root=doc.DocumentElement;if(root==null||root.Name!="Settings")throw new InvalidDataException("Invalid Lossless Scaling settings");
        var profiles=root["GameProfiles"];if(profiles==null){profiles=doc.CreateElement("GameProfiles");root.AppendChild(profiles);}
        string full=Path.GetFullPath(game), title="Portable Toolbox LSFG - "+full;
        System.Xml.XmlElement own=null,defaults=null;
        foreach(System.Xml.XmlNode n in profiles.ChildNodes){var e=n as System.Xml.XmlElement;if(e==null||e.Name!="Profile")continue;
            if(own==null&&e["Path"]!=null&&String.Equals(e["Path"].InnerText,full,StringComparison.OrdinalIgnoreCase))own=e;
            if(defaults==null&&(e["Path"]==null||String.IsNullOrWhiteSpace(e["Path"].InnerText)))defaults=e;
        }
        bool ready=own!=null&&own["Path"]!=null&&String.Equals(own["Path"].InnerText,full,StringComparison.OrdinalIgnoreCase)
          &&own["AutoScale"]!=null&&own["AutoScale"].InnerText=="true"&&own["FrameGeneration"]!=null&&own["FrameGeneration"].InnerText=="LSFG3"
          &&own["LSFG3Mode1"]!=null&&own["LSFG3Mode1"].InnerText=="FIXED"&&own["LSFG3Multiplier"]!=null&&own["LSFG3Multiplier"].InnerText==multiplier.ToString()
          &&own["ScalingType"]!=null&&own["ScalingType"].InnerText=="Off"&&Object.ReferenceEquals(profiles.FirstChild,own);
        if(ready||!write)return ready;
        if(own==null)own=defaults!=null?(System.Xml.XmlElement)defaults.CloneNode(true):doc.CreateElement("Profile");else profiles.RemoveChild(own);
        SetLsNode(own,"Title",title);SetLsNode(own,"Path",full);SetLsNode(own,"AutoScale","true");SetLsNode(own,"AutoScaleDelay","3");
        SetLsNode(own,"ScalingType","Off");SetLsNode(own,"LSFG3Mode1","FIXED");SetLsNode(own,"LSFG3Multiplier",multiplier.ToString());SetLsNode(own,"FrameGeneration","LSFG3");
        profiles.PrependChild(own);Directory.CreateDirectory(Path.GetDirectoryName(file));string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{doc.Save(temp);if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}finally{if(File.Exists(temp))File.Delete(temp);}return true;
    }
    void OpenBundledLossless(int multiplier){
        var exe=SharedAddon.Lossless(Directory.GetParent(FileIn(@"bin\larp.exe")).Parent.FullName);
        if(!File.Exists(exe))throw new FileNotFoundException(L("未找到便携包中的小黄鸭组件。","Bundled Lossless Scaling was not found."));
        string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Lossless Scaling\Settings.xml");
        string game=FileIn(@"bin\larp.exe");if(!File.Exists(game))throw new FileNotFoundException(L("找不到 LARP 主程序。","LARP executable not found."));
        var processes=Process.GetProcessesByName("LosslessScaling");
        try{if(processes.Length>0){if(!PrepareLosslessProfile(settings,game,multiplier,false))throw new IOException(L("请先退出正在运行的小黄鸭，再启动游戏，以便应用新的倍数。","Exit the running Lossless Scaling first so the selected multiplier can be applied."));Say(L("小黄鸭已在后台运行，等待游戏窗口。","Lossless Scaling is running and waiting for the game window."));return;}}
        finally{foreach(var process in processes)process.Dispose();}
        PrepareLosslessProfile(settings,game,multiplier,true);
        Process.Start(new ProcessStartInfo(exe,"-StartMinimized"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)});
        Say(L("小黄鸭已后台启动；游戏窗口出现后将自动启用 ","Lossless Scaling started in background; it will activate after the game window appears: ")+multiplier+"× LSFG 3.");
    }


    static string VdfValue(string source,string key){
        var match=System.Text.RegularExpressions.Regex.Match(source,"(?im)^\\s*\""+key+"\"\\s*\"([^\"\\r\\n]+)\"");
        return match.Success?match.Groups[1].Value:null;
    }
    static string LosslessInLibrary(string library){
        try {
            if(string.IsNullOrWhiteSpace(library) || library.Length<3 || library[1]!=':' || (library[2]!='\\' && library[2]!='/'))return null;
            var apps=Path.Combine(Path.GetFullPath(library),"steamapps");
            var manifest=Path.Combine(apps,"appmanifest_993090.acf");
            if(!File.Exists(manifest) || new FileInfo(manifest).Length>256*1024)return null;
            var data=File.ReadAllText(manifest);
            if(VdfValue(data,"appid")!="993090")return null;
            var dir=VdfValue(data,"installdir");
            if(string.IsNullOrWhiteSpace(dir)||dir=="."||dir==".."||dir.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return null;
            var exe=Path.Combine(apps,"common",dir,"LosslessScaling.exe");
            if(!File.Exists(exe) || (File.GetAttributes(exe)&FileAttributes.ReparsePoint)!=0)return null;
            var v=FileVersionInfo.GetVersionInfo(exe);
            string product=(v.ProductName??"").Replace(" ","");
            return product.IndexOf("LosslessScaling",StringComparison.OrdinalIgnoreCase)>=0?exe:null;
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(ArgumentException){return null;}
    }
    static string FindInstalledLosslessScaling(){
        var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var k in new[]{@"HKEY_CURRENT_USER\Software\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam"}){
            foreach(var field in new[]{"SteamPath","InstallPath"})try{
                var val=Microsoft.Win32.Registry.GetValue(k,field,null) as string;if(!string.IsNullOrWhiteSpace(val))roots.Add(val);
            }catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));
        var libraries=new HashSet<string>(roots,StringComparer.OrdinalIgnoreCase);
        foreach(var root in roots)try{
            var list=Path.Combine(root,"steamapps","libraryfolders.vdf");
            if(!File.Exists(list)||new FileInfo(list).Length>1024*1024)continue;
            foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(list),"(?im)^\\s*\"path\"\\s*\"([^\"\\r\\n]+)\""))
                libraries.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        foreach(var library in libraries){
            var exe=LosslessInLibrary(library);
            if(exe!=null)return exe;
        }
        return null;
    }
    void OpenLosslessScaling(bool store){
        try{
            if(store){
                Process.Start(new ProcessStartInfo("https://store.steampowered.com/app/993090/Lossless_Scaling/"){UseShellExecute=true});
                Say(L("已打开小黄鸭 Steam 官方页面。","Opened the Lossless Scaling Steam page."));
                return;
            }
            var exe=FindInstalledLosslessScaling();
            if(exe==null){
                MessageBox.Show(this,L("没找到本机的官方安装。请先安装或在 Steam 中验证小黄鸭文件，之后可从这里直接打开。","Official installation not found. Install or verify Lossless Scaling in Steam, then open it here."),L("小黄鸭 LSFG","Lossless Scaling"),MessageBoxButtons.OK,MessageBoxIcon.Information);
                return;
            }
            Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)});
            Say(L("已直接启动本机安装的小黄鸭。","Launched the installed Lossless Scaling executable directly."));
        }catch(Exception ex){Say(L("未能打开小黄鸭：","Could not open Lossless Scaling: ")+ex.Message);}
    }

    const string EnglishGuide=@"LARP | Windows NVIDIA (see build information for the installed version)

GET STARTED
1. Fully extract the package and run the toolbox beside the LARP folder. Click English or 简体中文 at the top right to switch the toolbox language. This does not change the game menus, subtitles, or messages printed by external scripts.
2. Set the folder of your own game installation containing game_scarlett_master.exe. Start with Series S on 6–12 GB of VRAM; Series X may suit 16 GB or more. The first run needs shader pre-warming. AMD and Intel GPUs require a compatible release.
3. F1 toggles borderless fullscreen; F2 opens subtitle settings; F5 toggles subtitles; F6 toggles the custom HUD; F7 toggles first person; F8 adjusts vehicle camera recentering where supported; F9 opens the built-in performance panel; F10 opens game settings. The selected trainer opens with F12 after you save the trainer choice and restart.

INPUT AND DISPLAY
Use game settings (the default) to let F10 control bindings, input devices and prompts without a toolbox override. You can still choose GTA5, force controller, or edit a toolbox preset. In the GTA5 preset, the controller's Y action maps to F. Edit Custom lets you change bindings, mouse sensitivity, vertical look and scroll directions. Enter NONE to unbind a key. Custom bindings are kept when switching modes and apply on the next start. Some game prompts may still show controller icons.
Intel XeSS FG and the old LARP co-op preview require their matching 1.2.6-rc.1 build. They are unavailable for the bundled 1.3.1 release candidate.
Frame generation settings are split into method and multiplier. DLSS and FSR provide 2×; MVFG offers 2× / 3× / 4× when supported. External Lossless Scaling is bundled. Selecting LSFG disables in-game frame generation and opens the bundled application at game launch. The toolbox configures a dedicated game profile with the selected 2× / 3× / 4× multiplier, starts it minimized, and automatically captures the windowed or borderless game. Do not enable internal frame generation simultaneously.

MIGRATION AND UPDATES
Close the game and stop pre-warming. In the old toolbox choose Export migration ZIP. In the new toolbox choose Import migration ZIP and select or drop the ZIP. The importer backs up data it replaces. Incompatible pipeline caches are skipped; other matching data is still restored.
Drop an EXE on Update LARP and choose Official update or Import community build. Community import works offline without an official hash or version whitelist. It replaces only the EXE, saves a rollback copy, and does not start the game. Use builds you trust for this Windows NVIDIA base; builds needing different DLLs or shaders need a matching package. Do not mix in DelusionFix. Repair runtime DLLs is separate.
The NVIDIA shader heap is an optional driver setting, not a texture budget; confirm before changing it.

SUBTITLES
The built-in recognizer uses radio, song and NPC data. No player download or legacy database import is required. Police radio is optional: the recognizer can use the already prepared legacy police database on this PC. F2 adjusts position, size, color and timing; F5 toggles captions. Toggle captions off and back on after changing timing.

TRAINER AND DELUXE PATCH
Exit the game and choose Off, Ghost or WorldSmith in Trainer settings. Only one of these trainers loads; the keyboard menu key is F12.

Credit: liusihang / Veyra LocalizationPlus (subtitles), LARP contributors (runtime), 喵喵 (portable package).
";
    const string DGuide=@"Delusion 2.0.0-experimental.1 | Windows

Use Open Delusion 2.0 and set the game folder and required runtimes in its native launcher. It uses separate saves, settings and caches; migrate saves deliberately via Saves & caches with both builds closed. Do not copy 1.7.2 binaries or cache into 2.0. The shared subtitle recognizer is already included. During 2.0 play use F2 for subtitle settings, F5 to toggle captions, and F6 to toggle the toolbox HUD (hidden by default). The co-op button and the other settings below are for 1.7.2 only.

LEGACY DELUSIONFIX v1.7.2

GET STARTED
The Support project link at the bottom right opens the bundled page for optional donations or a free GitHub star.
1. Fully extract the package and run the toolbox beside the DelusionFix folder. Click English or 简体中文 at the top right to switch the toolbox language. This does not change the game menus, subtitles, or messages printed by external scripts.
2. Set the folder of your own game installation containing game_scarlett_master.exe. Series S uses less VRAM; Series X is an option if your GPU has headroom. Both respect the resolution selected in F10. The upstream 8 GB label describes its 1080p preset, not a VRAM limit. The first run needs shader pre-warming. AMD and Intel GPUs require a compatible release.
3. F1 toggles borderless fullscreen; F2 opens subtitle settings; F5 toggles subtitles; F6 toggles the custom HUD; F7 toggles first person; F8 adjusts vehicle camera recentering where supported; F9 opens the built-in performance panel; F10 opens game settings. The selected trainer opens with F12 after you save the trainer choice and restart.

INPUT AND DISPLAY
Use game settings (the default) to let F10 control bindings, input devices and prompts without a toolbox override. You can still choose GTA5, force controller, or edit a toolbox preset. In the GTA5 preset, the controller's Y action maps to F. Edit Custom lets you change bindings, mouse sensitivity, vertical look and scroll directions. Enter NONE to unbind a key. Custom bindings are kept when switching modes and apply on the next start. Some game prompts may still show controller icons.
Frame generation settings are split into method and multiplier. DLSS and FSR provide 2×; MVFG offers 2× / 3× / 4× when supported. External Lossless Scaling is bundled. Selecting LSFG disables in-game frame generation and opens the bundled application at game launch. The toolbox configures a dedicated game profile with the selected 2× / 3× / 4× multiplier, starts it minimized, and automatically captures the windowed or borderless game. Do not enable internal frame generation simultaneously.

MIGRATION AND UPDATES
Close the game and stop pre-warming. In the old toolbox choose Export migration ZIP. In the new toolbox choose Import migration ZIP and select or drop the ZIP. The importer backs up data it replaces. Incompatible pipeline caches are skipped; other matching data is still restored.
Update DelusionFix accepts the official v1.7.0 and v1.7.1 executables when their companion files match this base. v1.7.1 recompiles shaders on the first run. For stock LARP, an unverified EXE, or a different shader set, use the matching full package and import only the compatible data. Repair runtime DLLs accepts the expected original larp2.zip and does not update LARP.
The NVIDIA shader heap is an optional driver setting, not a texture budget; confirm before changing it.

SUBTITLES
The built-in recognizer uses radio, song and NPC data. No player download or legacy database import is required. Police radio is optional: the recognizer can use the already prepared legacy police database on this PC. F2 adjusts position, size, color and timing; F5 toggles captions. Toggle captions off and back on after changing timing.

TRAINER AND DELUXE PATCH
Exit the game and choose Off, Ghost or WorldSmith in Trainer settings. Only one of these trainers loads; the keyboard menu key is F12.

Credit: liusihang / Veyra LocalizationPlus (subtitles), LARP contributors (runtime), 喵喵 (portable package).
";
    void ShowGuide(){
        var file=Path.Combine(root,"使用说明.txt");
        if(!File.Exists(file))throw new FileNotFoundException(L("缺少使用说明.txt，请完整解压便携包。","The guide is missing. Extract the complete portable package."));
        var body=IsD && English?@"Delusion 2.0.0-experimental.1

Open Delusion 2.0. In Setup select your own game folder and install the required runtimes. Use the native launcher for graphics, input, saves and shader cache. The portable pack includes no saves or caches.

SUBTITLES: Built-in radio, lyrics and NPC recognition; optional police lane when a prepared local database is present. In game: F2 settings, F5 subtitles, F6 toolbox HUD (initially hidden). Windowed or borderless mode recommended. If display FPS telemetry is unavailable, the HUD shows base FPS only.

Co-op preview requires the dedicated 2.0 build on both peers. Single player uses the original 2.0 engine.":English?EnglishGuide:File.ReadAllText(file,Encoding.UTF8);
        using(var dialog=new Form{Text=L("使用说明 / 字幕说明","Guide / Subtitles"),ClientSize=new Size(752,600),MinimumSize=new Size(650,450),
            StartPosition=FormStartPosition.CenterParent,BackColor=Bg,ForeColor=Ink,Font=Font}){
            var pane=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(16)};
            pane.RowStyles.Add(new RowStyle(SizeType.Absolute,40));pane.RowStyles.Add(new RowStyle(SizeType.Percent,100));pane.RowStyles.Add(new RowStyle(SizeType.Absolute,49));
            pane.Controls.Add(Caption(L("使用说明   /   字幕说明","Guide / Subtitles"),Accent,14,FontStyle.Bold),0,0);
            var content=new RichTextBox{Dock=DockStyle.Fill,Text=body,ReadOnly=true,DetectUrls=false,BackColor=Surface,ForeColor=Ink,
                Font=new Font("Microsoft YaHei UI",10),BorderStyle=BorderStyle.None,WordWrap=true,ScrollBars=RichTextBoxScrollBars.Vertical};
            pane.Controls.Add(content,0,1);
            var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(0,5,0,0)};
            var first=DialogButton(L("回到开头","Back to top"));var captions=DialogButton(L("跳到字幕章节","Go to subtitles"));var done=DialogButton(L("关闭","Close"));
            first.Click+=(s,e)=>{content.Focus();content.Select(0,0);content.ScrollToCaret();};
            captions.Click+=(s,e)=>{
                int at=content.Text.IndexOf(L("字幕使用","SUBTITLES"),StringComparison.Ordinal);
                if(at>=0){content.Focus();content.Select(at,0);content.ScrollToCaret();}
            };

            done.DialogResult=DialogResult.OK;bar.Controls.AddRange(new Control[]{first,captions,done});
            pane.Controls.Add(bar,0,2); dialog.Controls.Add(pane);dialog.CancelButton=done;
            dialog.ShowDialog(TopLevelControl??this);
        }
    }


    const string DelusionFolder="Delusion-2.0";
    string Delusion2Exe(){return Path.Combine(home,DelusionFolder,"Delusion.exe");}
    bool Delusion2Ready(){
        string dir=Path.Combine(home,DelusionFolder);
        var deps=new[]{dir,Path.Combine(dir,"bin"),Path.Combine(dir,"bin","shader-replace")};
        return deps.All(p=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0)
            && new[]{"Delusion.exe","BUILD.txt","options.ini",@"bin\larp.exe",@"bin\launch.ps1",@"bin\toolbox-companions.ps1",@"bin\toolbox-hud.py"}.All(f=>{
                string p=Path.Combine(dir,f);return File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
            });
    }

    const string DelusionLsProfileLabel="Portable Toolbox Delusion 2.0 - ";
    string DelusionRuntime(){return Path.GetDirectoryName(Delusion2Exe());}
    bool DelusionTrainerEnabled(){var f=Path.Combine(DelusionRuntime(),"trainer-enabled.txt");return File.Exists(f)&&File.ReadAllText(f).Trim()=="on";}
    string DelusionGame(){var f=Path.Combine(DelusionRuntime(),"f10-chinese.txt");bool chinese=!File.Exists(f)||File.ReadAllText(f).Trim()!="off";return Path.Combine(DelusionRuntime(),"bin",(chinese||DelusionTrainerEnabled()||(File.Exists(Path.Combine(DelusionRuntime(),"worldsmith-enabled.txt"))&&File.ReadAllText(Path.Combine(DelusionRuntime(),"worldsmith-enabled.txt")).Trim()=="on"))?"larp-trainer.exe":"larp.exe");}
    string LsSettings(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Lossless Scaling\Settings.xml");}
    static System.Xml.XmlDocument ReadDelusionLsSettings(string path){
        var doc=new System.Xml.XmlDocument();doc.XmlResolver=null;
        if(File.Exists(path)){
            var opts=new System.Xml.XmlReaderSettings{DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=5000000};
            using(var rd=System.Xml.XmlReader.Create(path,opts))doc.Load(rd);
        }
        return doc;
    }
    static System.Xml.XmlElement FindDelusionLsProfile(System.Xml.XmlDocument doc,string game){
        var profiles=doc.DocumentElement==null?null:doc.DocumentElement["GameProfiles"];
        if(profiles==null)return null;
        return profiles.ChildNodes.OfType<System.Xml.XmlElement>().FirstOrDefault(x=>x["Path"]!=null&&String.Equals(x["Path"].InnerText,game,StringComparison.OrdinalIgnoreCase));
    }
    static bool IsOwnDelusionLsProfile(System.Xml.XmlElement node){
        return node!=null && node["Title"]!=null && node["Title"].InnerText.StartsWith(DelusionLsProfileLabel,StringComparison.Ordinal);
    }
    static void MarkOrRemoveDelusionProfile(string path,string game,bool remove){
        var doc=ReadDelusionLsSettings(path);var own=FindDelusionLsProfile(doc,game);if(own==null)return;
        if(remove){if(!IsOwnDelusionLsProfile(own))return;own.ParentNode.RemoveChild(own);}
        else SetLsNode(own,"Title",DelusionLsProfileLabel+game);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{doc.Save(tmp);File.Replace(tmp,path,null);}finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    int DelusionLsMode(){int m;return int.TryParse(ReadProfile(Path.Combine(DelusionFolder,"lossless-profile.txt")),out m)&&m>=2&&m<=4?m:0;}
    void DelusionLosslessMode(){
        using(var f=new Form{Text=L("帧生成设置","Frame generation"),ClientSize=new Size(570,215),StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Bg,ForeColor=Ink,Font=Font}){
            bool hasLS=SharedAddon.HasBundledLossless(home);
            var hint=new Label{Text=hasLS?L("小黄鸭为外部插帧；MFG 为实验性 DLSS 3×。请使用无边框窗口，只开一种插帧；实际倍率需进游戏验证。","Lossless Scaling is external. MFG is experimental DLSS 3×. Use borderless mode and only one frame generator."):
                L("任选游戏自带插帧或实验性 DLSS MFG 3×。实际倍率需进游戏验证。","Choose native frame generation or experimental DLSS MFG 3×. Verify in game."),Left=18,Top=16,Width=528,Height=61};
            var combo=new ComboBox{ Name="DelusionLsMultiplier",Left=18,Top=81,Width=250,DropDownStyle=ComboBoxStyle.DropDownList};
            var modes=new object[]{L("使用游戏设置","Use game settings"),L("小黄鸭 2×","Lossless Scaling 2×"),L("小黄鸭 3×","Lossless Scaling 3×"),L("小黄鸭 4×","Lossless Scaling 4×"),L("DLSS + MFG 3×（实验）","DLSS + MFG 3× (experimental)")};
            int[] ids=BundlePrune.ChoiceIds(modes.Length,1,3,hasLS);
            combo.Items.AddRange(ids.Select(i=>modes[i]).ToArray());
            int mode=DelusionLsMode();bool mfg=ReadProfile(Path.Combine(DelusionFolder,"lossless-profile.txt"))=="mfg3";
            combo.SelectedIndex=Math.Max(0,Array.IndexOf(ids,mfg?4:mode>0?mode-1:0));
            var open=new Button{Text=L("打开本机小黄鸭","Open installed app"),Left=18,Top=146,Width=165,Height=33};
            open.Click+=(i,j)=>OpenLosslessScaling(false);
            var save=new Button{Text=L("保存","Save"),Left=360,Top=146,Width=87,Height=33,DialogResult=DialogResult.OK};
            var cancel=new Button{Text=L("取消","Cancel"),Left=457,Top=146,Width=87,Height=33,DialogResult=DialogResult.Cancel};
            f.Controls.AddRange(new Control[]{hint,combo,save,cancel});if(hasLS)f.Controls.Add(open);else open.Dispose();f.AcceptButton=save;f.CancelButton=cancel;
            if(f.ShowDialog(TopLevelControl??this)!=DialogResult.OK)return;
            int choice=ids[combo.SelectedIndex];bool nextMfg=choice==4;int next=choice==0||nextMfg?0:choice+1;
            if(next==0&&IsOwnDelusionLsProfile(FindDelusionLsProfile(ReadDelusionLsSettings(LsSettings()),DelusionGame()))){
                var procs=Process.GetProcessesByName("LosslessScaling");
                try{if(procs.Length>0)throw new IOException(L("请先退出小黄鸭，再关闭联动。","Exit Lossless Scaling before disabling integration."));}
                finally{foreach(var p in procs)p.Dispose();}
                MarkOrRemoveDelusionProfile(LsSettings(),DelusionGame(),true);
            }
            ReplaceText(Path.Combine(DelusionFolder,"lossless-profile.txt"),nextMfg?"mfg3":next.ToString(),Encoding.ASCII);
            Say(nextMfg?L("已选择实验性 DLSS + MFG 3×；下次启动生效，实际效果需验证。","Experimental DLSS + MFG 3× selected; verify in game."):next>0?L("已保存小黄鸭倍数：","Saved LSFG multiplier: ")+next+"×":L("已恢复游戏内插帧设置。","Using game frame generation settings."));
        }
    }
    bool StartDelusionLossless(){
        int multiplier=DelusionLsMode();
        if(multiplier==0||!SharedAddon.HasBundledLossless(home))return false;
        string installed=FindInstalledLosslessScaling();
        if(installed==null){Say(L("本机没找到 Steam 安装的小黄鸭，继续走 2.0 原生设置。","Steam installation not found; using native Delusion settings."));return false;}
        string settings=LsSettings(), game=DelusionGame();
        var existing=FindDelusionLsProfile(ReadDelusionLsSettings(settings),game);
        if(existing!=null&&!IsOwnDelusionLsProfile(existing)){
            Say(L("已存在这个 EXE 的自定义小黄鸭配置，工具箱不覆盖，请在小黄鸭里手动启用。","Your custom profile was not overwritten. Enable it in Lossless Scaling."));return false;
        }
        var procs=Process.GetProcessesByName("LosslessScaling");
        try{
            if(procs.Length>0){
                if(existing==null||!PrepareLosslessProfile(settings,game,multiplier,false)){
                    Say(L("小黄鸭正在运行。请先退出它，下次启动 2.0 时应用新倍数。","Restart Lossless Scaling before applying the new multiplier."));return false;
                }
                return true;
            }
        }finally{foreach(var p in procs)p.Dispose();}
        PrepareLosslessProfile(settings,game,multiplier,true);
        MarkOrRemoveDelusionProfile(settings,game,false);
        using(var p=Process.Start(new ProcessStartInfo(installed,"-StartMinimized"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(installed)})){
            if(p==null)return false;
        }
        Say(L("小黄鸭已启动，等待 2.0 单机窗口：","Lossless Scaling started for the Delusion single-player window: ")+multiplier+"×");
        return true;
    }
    bool HasDelusionChinese(){
        var build=Path.Combine(DelusionRuntime(),"BUILD.txt");
        return File.Exists(Path.Combine(DelusionRuntime(),"Delusion-ZH.exe")) &&
            File.Exists(build) && File.ReadLines(build).FirstOrDefault(s=>!String.IsNullOrWhiteSpace(s))=="Delusion 2.0.0-experimental.1";
    }
    void OpenDelusionSection(string tab,string body){
        var page=tab=="Setup"?"setup":tab=="Graphics"?"graphics":tab=="Game settings"?"settings":null;
        if(!English && page!=null && HasDelusionChinese()){OpenDelusion2Core(page);return;}
        MessageBox.Show(TopLevelControl??this,body,tab,MessageBoxButtons.OK,MessageBoxIcon.Information);
        OpenDelusion2Core(null);
    }

    void DelusionUpdate(string path){
        path=SelectFile(path,".zip");
        using(var f=new Form{Text=L("导入 Delusion 2.x 更新","Import Delusion 2.x update"),ClientSize=new Size(590,210),StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Bg,ForeColor=Ink,Font=Font}){
            var hint=new Label{Text=L("请粘贴作者发布页列出的 ZIP SHA-256。仅导入官方整包，不启动 EXE；存档、设置和工具箱组件不被覆盖。","Paste the ZIP SHA-256 shown on the upstream release page. Your saves, settings and toolbox files are kept."),Left=16,Top=15,Width=550,Height=58};
            var hash=new TextBox{Left=16,Top=79,Width=548,MaxLength=80};
            var go=new Button{Text=L("校验并导入","Verify and import"),Left=324,Top=146,Width=130,Height=35,DialogResult=DialogResult.OK};
            var cancel=new Button{Text=L("取消","Cancel"),Left=464,Top=146,Width=100,Height=35,DialogResult=DialogResult.Cancel};
            f.Controls.AddRange(new Control[]{hint,hash,go,cancel});f.AcceptButton=go;f.CancelButton=cancel;
            if(f.ShowDialog(TopLevelControl??this)==DialogResult.OK)RunPy(L("导入 Delusion 2.x 更新","Import Delusion 2.x update"),Path.Combine(DelusionFolder,"导入更新.py"),hash.Text.Trim(),path);
        }
    }
    void OpenDelusion2(){OpenDelusion2Core(null);}
    void OpenDelusion2Core(string page){
        if(!Delusion2Ready())throw new IOException(L("Delusion 2.0 配套文件不完整，请完整解压。","Delusion 2.0 files are incomplete. Extract the full package."));
        var running=Process.GetProcessesByName("larp").Concat(Process.GetProcessesByName("larp-trainer")).Concat(Process.GetProcessesByName("larp-coop-local")).ToArray();
        try{if(running.Length!=0){Say(L("请先退出正在运行的游戏或预热。","Close the running game or pre-warm first."));return;}}
        finally{foreach(var p in running)p.Dispose();}
        Say(L("首次在新版启动器里选游戏目录，并安装 Setup 标为必需的运行库。进游戏后：F2 字幕设置 / F5 字幕开关 / F6 HUD。","Select your game and install the required runtimes in Setup. In-game: F2 caption settings / F5 captions / F6 HUD."));
        bool ls=false;
        if(page==null)try{ls=StartDelusionLossless();}catch(Exception ex){Say(L("小黄鸭未联动：","LSFG could not start: ")+ex.Message);}
        bool chinese=!English&&HasDelusionChinese();
        if(!English&&!chinese)Say("当前版本没有匹配的中文启动器，打开原版。");
        string entry=chinese?Path.Combine(DelusionRuntime(),"Delusion-ZH.exe"):Delusion2Exe();
        string[] argv=chinese&&page!=null?new[]{"--page="+page}:new string[0];
        Run(L("Delusion 2.0 原生启动器","Delusion 2.0 native launcher"),entry,argv,null,false,DelusionRuntime(),ls);
    }
    void LaunchLegacy(){
        var choice=MessageBox.Show(TopLevelControl??this,
            L("「是」启动 Series S；「否」启动 Series X；「取消」返回。","Yes: Series S. No: Series X. Cancel: return."),
            L("旧版 DelusionFix 1.7.2","Legacy DelusionFix 1.7.2"),MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
        if(choice!=DialogResult.Cancel)Launch(choice==DialogResult.No);
    }
    void Launch(bool x){
        if(!GameReady()){Configure();if(!GameReady())return;}
        string frame=ReadProfile("framegen-profile.txt");
        if(frame.StartsWith("lsfg")){
            if(SharedAddon.HasBundledLossless(home))OpenBundledLossless(frame=="lsfg3"?3:frame=="lsfg4"?4:2);
            else Say(L("便携版小黄鸭已移除，本次使用游戏内插帧设置。","Bundled Lossless Scaling was removed. Using game frame generation settings."));
        }
        var a=new List<string>{"-NoProfile","-ExecutionPolicy","Bypass","-File",FileIn("start.ps1")};
        if(x)a.Add("-SeriesX");
        a.Add("-ToolboxOwned");
        Run(x?L("启动 Series X","Launch Series X"):L("启动 Series S","Launch Series S"),ps,a.ToArray(),null,true);
    }
    void DriverMenu(){
        if(!Confirm(L("打开 NVIDIA 驱动设置窗口？这里只打开菜单；写入前仍会要求确认，可能需要管理员权限。","Open the NVIDIA driver settings menu? Applying a change still requires confirmation and may need administrator access.")))return;
        Process.Start(new ProcessStartInfo(ps,Args(new[]{"-NoProfile","-NoExit","-ExecutionPolicy","Bypass","-File",FileIn("nvidia-shader-heap.ps1")})){UseShellExecute=true,WorkingDirectory=home});
        Say(L("已打开 NVIDIA 着色器堆菜单。","Opened the NVIDIA shader heap menu."));
    }
    string SelectFile(string path,string extension){
        var p=Path.GetFullPath(path);
        if(!File.Exists(p)||!String.Equals(Path.GetExtension(p),extension,StringComparison.OrdinalIgnoreCase))throw new IOException(L("请选择有效的 ","Choose a valid ")+extension+L(" 文件。"," file."));
        return p;
    }
    void Choose(string title,string types,Action<string> action){
        using(var d=new OpenFileDialog{Title=title,Filter=types,CheckFileExists=true,Multiselect=false}){
            if(d.ShowDialog(TopLevelControl??this)==DialogResult.OK)action(d.FileName);
        }
    }
    void Export(){
        using(var d=new SaveFileDialog{Filter=L("ZIP 文件|*.zip","ZIP files|*.zip"),AddExtension=true,DefaultExt="zip",FileName=Family+L("-迁移-","-migration-")+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".zip",OverwritePrompt=true}){
            if(d.ShowDialog(TopLevelControl??this)!=DialogResult.OK)return;
            if(File.Exists(d.FileName))throw new IOException(L("为保留原备份，请换一个文件名。","Choose a new file name to keep the existing backup."));
            RunPy(L("导出存档 / 设置 / 缓存","Export saves / settings / cache"),IsD?Path.Combine(DelusionFolder,"迁移包.py"):"migration.py",null,"export",d.FileName);
        }
    }
    void Import(string p){
        p=SelectFile(p,".zip");
        if(Confirm(IsD?L("导入会合并同一游戏的存档、备份被覆盖项，并逐项匹配设置。请先退出游戏、预热和原生启动器。继续？","Import merges matching saves, backs up overwritten files and maps compatible settings. Close the game, pre-warm and native launcher first. Continue?"):L("导入会替换目标包内有匹配项的整组数据，原数据会先备份。请确认已退出游戏和预热。继续？","Import replaces each matching data group after backing it up. Close the game and stop pre-warming before continuing. Continue?")))
            RunPy(L("导入迁移包","Import migration ZIP"),IsD?Path.Combine(DelusionFolder,"迁移包.py"):"migration.py","YES","import",p);
    }
    void Update(string p){
        p=SelectFile(p,".exe");
        if(IsD){
        if(Confirm(L("只换已经核实与本底包兼容的 DelusionFix EXE，不换着色器或运行库。LARP 原版或其他分支请用对应整包，再导入迁移包。确认已退出游戏？","Only verified DelusionFix executables for this base can be applied. For stock LARP or a different branch, use its full package and import a migration ZIP. Exit the game before continuing.")))
            RunPy(L("更新 DelusionFix EXE","Update DelusionFix EXE"),"update_portable.py",p);
        }else{
            RunPy(L("更新 LARP EXE","Update LARP EXE"),"update_portable.py",p);
        }
    }
    string TrainerLabel(){return SharedAddon.TrainerLabel(root,IsD?"D":"L",English);}
    void TrainerSettings(){
        SharedAddon.TrainerSettings(root,IsD?"D":"L",English,TopLevelControl as Form??this,Say);
        buttons[13].Text=TrainerLabel();
    }
    void InstallDlc(){
        var running=Process.GetProcessesByName("larp").Concat(Process.GetProcessesByName("larp-trainer")).ToArray();
        try{if(running.Length>0)throw new IOException(L("请先关闭游戏，再安装补丁。","Close the game before installing the patch."));}
        finally{foreach(var p in running)p.Dispose();}
        if(IsD){
            string ini=Path.Combine(DelusionRuntime(),"options.ini");
            if(!Delusion2Ready())throw new IOException(L("Delusion 2.0 文件不完整。","Delusion 2.0 files are incomplete."));
            var choice=MessageBox.Show(TopLevelControl??this,L("启用豪华版与 Vice City Pack？\n是：启用；否：关闭；取消：不修改。","Enable Ultimate and Vice City Pack?\nYes: enable; No: disable; Cancel: leave unchanged."),L("豪华版内容","Deluxe content"),MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
            if(choice==DialogResult.Cancel)return;
            string content=File.ReadAllText(ini,Encoding.UTF8);
            var rx=new System.Text.RegularExpressions.Regex(@"(?m)^(\s*licenses\s*=\s*)[^\r\n]*(\r?)$");
            if(rx.Matches(content).Count!=1)throw new IOException(L("授权配置不唯一，未作修改。","License setting is missing or duplicated."));
            string next=rx.Replace(content,m=>m.Groups[1].Value+(choice==DialogResult.Yes?"all":"none")+m.Groups[2].Value);
            string tmp=ini+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllText(tmp,next,new UTF8Encoding(true));File.Replace(tmp,ini,null);}finally{if(File.Exists(tmp))File.Delete(tmp);}
            Say(choice==DialogResult.Yes?L("已启用豪华版内容；下次启动生效。","Deluxe content enabled for the next launch."):L("已关闭豪华版内容；下次启动生效。","Deluxe content disabled for the next launch."));return;
        }
        var target=FileIn(@"bin\larp.exe");
        if(!File.Exists(target)||!File.Exists(FileIn("patch_larp.py")))throw new FileNotFoundException(L("找不到程序或补丁脚本。","Executable or patch script missing."));
        RunPy(L("安装豪华版补丁","Install deluxe patch"),"patch_larp.py",null,target);
    }
    void RuntimeZip(string p){
        p=SelectFile(p,".zip");
        if(Confirm(L("只接受预期的原版 larp2.zip，修复会更换包内运行库。继续？","Repair replaces the bundled runtime files and accepts only the expected original larp2.zip. Continue?")))
            RunPy(L("修复运行库","Repair runtime"),"migration.py",null,"runtime",p);
    }
    void RunPy(string label,string script,string input,params string[] values){
        if(!File.Exists(py))throw new FileNotFoundException(L("缺少 Python，请完整解压当前组便携包。","Python is missing. Extract this edition fully."));
        var a=new List<string>{"-B","-X","utf8",FileIn(script)};a.AddRange(values);Run(label,py,a.ToArray(),input);
    }
    async void Run(string label,string exe,string[] values,string input,bool ownGame=false,string workDir=null,bool lsfg=false){
        busy=true; languageButton.Enabled=false; foreach(var b in buttons)if(!b.IsDisposed)b.Enabled=false;
        Say(L("开始：","Starting: ")+label);
        OwnedGameJob owned=null;
        try{
            if(ownGame){owned=new OwnedGameJob();gameJob=owned;}
            var info=new ProcessStartInfo(exe,Args(values)){WorkingDirectory=workDir??home,UseShellExecute=false,
                CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
            if(lsfg)info.EnvironmentVariables["TOOLBOX_DF2_LSFG"]="1";
            int result=await Task.Run(()=>{
                using(var p=new Process{StartInfo=info}){
                    p.OutputDataReceived+=(s,e)=>{if(e.Data!=null)Post(e.Data);};
                    p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)Post(e.Data);};
                    p.Start();
                    if(owned!=null)try{owned.Assign(p);}catch{try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}throw;}
                    p.BeginOutputReadLine();p.BeginErrorReadLine();
                    using(var stdin=new StreamWriter(p.StandardInput.BaseStream,new UTF8Encoding(false))){
                        if(owned!=null)stdin.WriteLine("LARP_TOOLBOX_OWNED"); else if(input!=null)stdin.WriteLine(input);
                    }
                    p.WaitForExit();return p.ExitCode;
                }
            });
            Say(result==0?L("已完成：","Completed: ")+label:L("未完成：","Not completed: ")+label+L("（退出码 "," (exit code ")+result+"）");
        }catch(Exception ex){Say(L("未完成：","Not completed: ")+ex.Message);}
        finally{if(owned!=null){owned.Dispose();gameJob=null;}busy=false;if(!closingGame&&!IsDisposed){languageButton.Enabled=true;foreach(var b in buttons)if(!b.IsDisposed)b.Enabled=true;RefreshStatus();}}
    }
    internal bool VerifyIntegrated(){
        using(var coopDialog=MakeCoopDialog(new CoopFields())){
            var mode=coopDialog.Controls.Find("CoopMode",true);
            if(mode.Length!=1||((ComboBox)mode[0]).Items.Count!=2||coopDialog.Controls.Find("CoopPeer",true).Length!=1)return false;
            ((ComboBox)mode[0]).SelectedIndex=1;
            if(((TextBox)coopDialog.Controls.Find("CoopKey",true)[0]).Text.Length!=64)return false;
        }
        if(!PrivateCoopAddress("192.168.2.3")||PrivateCoopAddress("8.8.8.8")||PrivateCoopAddress("127.0.0.1"))return false;
        if(IsD)return Delusion2Ready() && File.Exists(py) && SharedAddon.CaptionsPresent(root) && File.Exists(FileIn("support.html")) && buttons[0].Text.Contains("2.0") && buttons[2].Text.Contains(L("预热线程数","Preload CPU threads")) && buttons[5].Text.Contains("MFG") && buttons[6].Parent!=null && buttons[7].Parent!=null && buttons[8].Parent!=null && File.Exists(FileIn(Path.Combine(DelusionFolder,"迁移包.py"))) && File.Exists(FileIn(Path.Combine(DelusionFolder,"导入更新.py"))) && buttons[14].Name=="CoopPreviewEntry" && buttons[14].Parent!=null && buttons[15].Parent!=null && buttons[13].Parent!=null;
        if(!File.Exists(py)||Required.Any(f=>!File.Exists(FileIn(f)))||!File.Exists(FileIn("support.html"))||File.Exists(FileIn("invalid.fake")))return false;
        using(var dlg=CreateSupportDialog()){
            var found=dlg.Controls.Find("GitHubStar",true);
            if(found.Length!=1||!object.Equals(found[0].Tag,SupportUrl)||dlg.Controls.Find("SupportHtml",true).Length!=1)return false;
        }
        return supportLink.Text==L("支持项目","Support project") && CheckGameInputDialog() && CustomCheck() && buttons.Count==18
            && new[]{2,3,4,5,6,7,8,9,11,12,13,14,15,16,17}.All(i=>buttons[i].Parent!=null)
            && buttons[15].Text.Contains(L("安装豪华版补丁","Install deluxe patch")) && buttons[14].Name=="CoopPreviewEntry"
            && FrameProfileValue(6,0)=="xefg2" && FrameProfileValue(6,1)=="xefg3" && FrameProfileValue(6,2)=="xefg4"
            && FrameProfileValue(7,0)=="streamline2" && FrameProfileValue(7,2)=="streamline4" && FrameProfileValue(2,0)=="dlss2" && FrameProfileValue(4,4)=="mvfg6" && buttons[8].Text.Contains(Family);
    }
}




internal static class PreloadThreadDialog {
    internal static void Show(Form owner,string root,bool english,Action<string> report){
        var profile=Path.Combine(root,"preload-threads.txt");
        int max=Math.Min(32,Math.Max(1,Environment.ProcessorCount));
        using(var f=new Form {Text=english?"Preload CPU threads":"预热 CPU 线程数",Width=440,Height=210,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,BackColor=owner.BackColor,ForeColor=owner.ForeColor,Font=owner.Font}){
            var notice=new Label{Text=english?"0 = engine default. Changes apply after restarting, including in-game preloading.":"0 = 由本组引擎自动决定。重启游戏后生效，包括游戏内预热。",Left=18,Top=17,Width=382,Height=50};
            var n=new NumericUpDown{Name="PreloadCPUThreads",Minimum=0,Maximum=max,Left=18,Top=67,Width=125};
            int existing;
            if(File.Exists(profile)&&int.TryParse(File.ReadAllText(profile).Trim(),out existing)&&existing>=0&&existing<=max)n.Value=existing;
            var save=new Button{Text=english?"Save":"保存",Left=294,Top=112,Width=105,Height=35,DialogResult=DialogResult.OK};
            var cancel=new Button{Text=english?"Cancel":"取消",Left=176,Top=112,Width=105,Height=35,DialogResult=DialogResult.Cancel};
            f.AcceptButton=save;f.CancelButton=cancel;f.Controls.AddRange(new Control[]{notice,n,cancel,save});
            if(f.ShowDialog(owner)!=DialogResult.OK)return;
            File.WriteAllText(profile,((int)n.Value).ToString(System.Globalization.CultureInfo.InvariantCulture),Encoding.ASCII);
            report(english?"Preload CPU setting saved; restart the game to apply.":"预热线程数已保存。重启游戏后生效。");
        }
    }
}
