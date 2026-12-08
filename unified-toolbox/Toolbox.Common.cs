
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
    OwnedGameJob gameJob;
    Button languageButton;
    bool English;
    readonly bool IsD;
    string Family {get{return IsD?"DelusionFix":"LARP";}}
    internal Func<bool> OtherEditionBusy;
    internal Action<bool> SwitchLanguage;
    internal bool UnifiedWorking {get{return busy||gameJob!=null;}}
    internal bool UnifiedEnglish {get{return English;}}
    internal string UnifiedLog {get{return log.Text;} set{log.Text=value;log.SelectionStart=log.TextLength;log.ScrollToCaret();}}
    string L(string zh,string en){return English?en:zh;}
    static bool ReadEnglish(string home){
        try{return File.ReadAllText(Path.Combine(home,"toolbox-language.txt")).Trim()=="en";}
        catch(IOException){return false;} catch(UnauthorizedAccessException){return false;}
    }
    static readonly string[] Required = {
        "start.ps1","migration.py","update_portable.py",
        "nvidia-shader-heap.ps1","options.ini","framegen-profile.ps1","input-profile.ps1", @"RadioSub\install_subtitles.py"
    };
    internal Toolbox(string dir,bool dEdition,bool? language=null) {
        IsD=dEdition; root=dir; home=dir; English=language??ReadEnglish(home);
        py=Path.Combine(home,@"python\python.exe");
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
        badge.BackColor=Color.FromArgb(32,49,52); badge.TextAlign=ContentAlignment.MiddleCenter;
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
        actions.Dock=DockStyle.Fill; actions.AutoScroll=true; actions.Margin=new Padding(0); top.Controls.Add(actions,0,2);
        var grid=new TableLayoutPanel{Dock=DockStyle.Top,ColumnCount=3,RowCount=10,AutoSize=true,
            Margin=new Padding(0),GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
        for(int i=0;i<3;i++)grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        foreach(int h in new[]{28,61,28,61,28,61,61,61,28,61})grid.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        actions.Controls.Add(grid);
        Section(grid,0,L("01    启动游戏","01    LAUNCH"));
        Section(grid,2,L("02    控制与画面","02    INPUT & DISPLAY"));
        Section(grid,4,L("03    文件与维护","03    FILES & MAINTENANCE"));
        Section(grid,8,L("04    联机测试","04    CO-OP PREVIEW"));
        if(IsD)Add(grid,0,L("启动 Series S\n偏重流畅与显存节省","Launch Series S\nLower VRAM usage"),()=>Launch(false));
        else Add(grid,0,L("启动 Series S\n推荐：6–12 GB 显存","Launch Series S\nSuggested: 6–12 GB VRAM"),()=>Launch(false));
        if(IsD)Add(grid,1,L("启动 Series X\n更高画质，显存开销更大","Launch Series X\nHigher quality, more VRAM"),()=>Launch(true));
        else Add(grid,1,L("启动 Series X\n推荐：16 GB 或以上","Launch Series X\nSuggested: 16 GB+ VRAM"),()=>Launch(true));
        Add(grid,2,L("设置游戏目录\n选择游戏本体文件夹","Set game folder\nChoose the game directory"),Configure);
        Add(grid,3,L("键鼠 / 手柄\n游戏设置 / GTA5 / 自定义","Input mode\nGame settings / Presets"),InputMode);
        Add(grid,4,L("帧生成设置\n方式 / 倍数 / 小黄鸭","Frame generation\nMethod / multiplier / LSFG"),FrameMode);
        Add(grid,5,L("NVIDIA 着色器堆\n可缓解部分闪退","NVIDIA shader heap\nMay reduce some crashes"),()=>DriverMenu());
        Add(grid,6,L("导出迁移包\n存档、设置与缓存","Export migration ZIP\nSaves, settings & cache"),Export);
        Add(grid,7,L("导入迁移包\n选择或拖入 ZIP","Import migration ZIP\nSelect or drop a ZIP"),()=>Choose(L("导入迁移包","Import migration ZIP"),L("ZIP 文件|*.zip","ZIP files|*.zip"),Import),Import);
        if(IsD)Add(grid,8,L("更新 DelusionFix\n选择或拖入同底包 EXE","Update DelusionFix\nSelect or drop compatible EXE"),()=>Choose(L("选择已解压的 DelusionFix EXE","Choose an extracted DelusionFix EXE"),"DelusionFix EXE|*.exe",Update),Update);
        else Add(grid,8,L("更新 LARP\n选择或拖入同底包 EXE","Update LARP\nSelect or drop compatible EXE"),()=>Choose(L("选择已解压的 LARP EXE","Choose an extracted LARP EXE"),"LARP EXE|*.exe",Update),Update);
        Add(grid,9,L("安装字幕包\n拖入播放器 / 双卷 / 四库","Install subtitles\nPlayer / volumes / four ZIPs"),()=>Choose(L("选择播放器、双卷或四库任一 ZIP","Choose a player, volume or database ZIP"),L("字幕包|*.zip;*.001;*.002","Subtitle packages|*.zip;*.001;*.002"),Subtitles),Subtitles);
        Add(grid,10,L("使用说明 / 字幕说明\n在工具箱内查看","Guide / Subtitles\nRead in the toolbox"),ShowGuide);
        Add(grid,11,L("补运行库 DLL\n选择或拖入原版 larp2.zip","Repair runtime DLLs\nSelect or drop original larp2.zip"),()=>Choose(L("选择原版 larp2.zip","Choose the original larp2.zip"),L("ZIP 文件|*.zip","ZIP files|*.zip"),RuntimeZip),RuntimeZip);
        Add(grid,12,L("打开当前组文件夹","Open this edition folder"),()=>Process.Start(new ProcessStartInfo(root){UseShellExecute=true}));
        Add(grid,13,TrainerLabel(),TrainerSettings);
        Add(grid,14,L("联机测试\n本机双开 / 局域网","Co-op preview\nSame PC / private LAN"),OpenCoopPreview);
        buttons[14].Name="CoopPreviewEntry";
        grid.SetColumnSpan(buttons[14],3);
        Add(grid,15,L("安装豪华版补丁\n一键安装 DLC 补丁","Install deluxe patch\nInstall DLC patch"),InstallDlc);
        top.Controls.Add(Caption(L("操作记录","Operation log"),Ink,10,FontStyle.Bold),0,3);
        log.Dock=DockStyle.Fill; log.Multiline=true; log.ReadOnly=true; log.ScrollBars=ScrollBars.Vertical;
        log.Font=new Font("Microsoft YaHei UI",9); log.BackColor=Color.FromArgb(17,24,30);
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
        bottom.Controls.Add(supportLink,1,0);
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
            Margin=new Padding(0),TextAlign=ContentAlignment.MiddleLeft,LinkColor=Accent,ActiveLinkColor=Ink,VisitedLinkColor=Accent,TabStop=true};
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

    static readonly Color Bg=Color.FromArgb(13,19,24), Surface=Color.FromArgb(26,37,47),
        Ink=Color.FromArgb(238,246,249), Muted=Color.FromArgb(165,189,200), Accent=Color.FromArgb(110,226,201);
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
        string current=GameReady()?GameDir():L("未设置或路径无效","Not set or invalid path");
        status.Text=L("游戏目录  /  ","Game folder  /  ")+current+L("      |      输入  /  ","      |      Input  /  ")+InputLabel();
    }
    string ReadProfile(string fn){var p=FileIn(fn);return File.Exists(p)?File.ReadAllText(p).Trim():"";}
    void Add(TableLayoutPanel panel,int n,string title,Action click,Action<string> drop=null,TableLayoutPanel footer=null){
        bool primary=n==0;
        var b=new Button{Text=title,Dock=DockStyle.Fill,Margin=new Padding(2,4,7,5),
            Cursor=Cursors.Hand,UseVisualStyleBackColor=false,FlatStyle=FlatStyle.Flat,
            BackColor=primary?Accent:Surface,ForeColor=primary?Color.FromArgb(14,39,37):Ink,
            TextAlign=ContentAlignment.MiddleLeft,
            Padding=new Padding(11,0,0,0),
            Font=new Font("Microsoft YaHei UI",English?9:10,primary?FontStyle.Bold:FontStyle.Regular)};
        b.FlatAppearance.BorderColor=primary?Accent:Color.FromArgb(56,76,88);
        b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(146,243,219):Color.FromArgb(37,57,68);
        b.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(94,204,179):Color.FromArgb(42,67,79);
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
        int row=n<3?1:n<6?3:n<9?5:n<12?6:n<14?7:n==14?9:7;
        panel.Controls.Add(b,n==14?0:n%3,row); buttons.Add(b);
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
    void OpenCoopPreview(){
        string runner=FileIn(@"bin\coop-local.ps1");
        if(!File.Exists(runner)||!File.Exists(FileIn(@"bin\larp-coop-local.exe"))){
            Say(L("本组还没有完整的联机测试文件。普通启动不受影响。","This edition does not have the complete co-op preview files. Normal launch is unaffected."));
            return;
        }
        var fields=new CoopFields();
        using(var d=MakeCoopDialog(fields)){if(d.ShowDialog(TopLevelControl??this)!=DialogResult.OK)return;}
        if(fields.Lan&&!File.Exists(FileIn(@"bin\coop_lan.py"))){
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
                finally{process.Dispose();}
            });
        };
        if(!process.Start()){process.Dispose();throw new IOException(L("未能启动联机测试。","Could not start preview."));}
        if(fields.Lan)process.StandardInput.WriteLine(fields.Key);
        process.StandardInput.Close();
        process.BeginErrorReadLine();process.BeginOutputReadLine();process.EnableRaisingEvents=true;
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
    void FrameMode(){
        using(var d=new Form{Text=L("帧生成设置","Frame generation"),StartPosition=FormStartPosition.CenterParent,
            ClientSize=new Size(500,258),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
            Font=Font,BackColor=Bg,ForeColor=Ink}){
            var methodLabel=new Label{Text=L("插帧方式","Method"),Left=20,Top=22,Width=115,Height=28};
            var method=new ComboBox{Left=140,Top=18,Width=334,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            method.Items.AddRange(new object[]{L("使用游戏 F10 设置","Use game F10 settings"),L("关闭插帧","Frame generation off"),"DLSS","FSR","MVFG",L("小黄鸭 LSFG（外部）","Lossless Scaling LSFG (external)")});
            var ratioLabel=new Label{Text=L("插帧倍数","Multiplier"),Left=20,Top=66,Width=115,Height=28};
            var ratio=new ComboBox{Left=140,Top=62,Width=334,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            var hint=new Label{Left=20,Top=105,Width=455,Height=64,ForeColor=Muted};
            var open=new Button{Text=L("打开小黄鸭","Open Lossless Scaling"),Left=20,Top=187,Width=170,Height=34};
            var save=new Button{Text=L("保存","Save"),Left=284,Top=187,Width=90,Height=34,DialogResult=DialogResult.OK};
            var cancel=new Button{Text=L("取消","Cancel"),Left=384,Top=187,Width=90,Height=34,DialogResult=DialogResult.Cancel};
            string current=ReadProfile("framegen-profile.txt");
            int m=current=="off"?1:current.StartsWith("dlss")?2:current.StartsWith("fsr")?3:current.StartsWith("mvfg")?4:current.StartsWith("lsfg")?5:0;
            method.SelectedIndexChanged+=(sender,args)=>{
                ratio.Items.Clear();int selected=method.SelectedIndex;
                if(!IsD&&(selected==2||selected==4))ratio.Items.AddRange(new object[]{"2×","3×","4×","5×","6×"});
                else if(IsD&&(selected==2||selected==3))ratio.Items.Add("2×");
                else if(selected==3||selected==4||selected==5)ratio.Items.AddRange(new object[]{"2×","3×","4×"});
                else ratio.Items.Add(L("由游戏决定","Controlled by game"));
                ratio.SelectedIndex=0;ratio.Enabled=ratio.Items.Count>1;
                open.Enabled=selected==5;
                hint.Text=selected==5?L("选择后自动关闭游戏内插帧。不支持与游戏内插帧叠加。","Disables internal frame generation; do not stack the two."):
                    L("下次启动生效。实际支持取决于显卡、驱动和所选方式。","Applies at next launch. Actual support depends on GPU, driver and method.");
                if(!IsD&&current.StartsWith("xefg"))hint.Text=L("当前旧 XeSS 预设与这个 RC 不配套；请选择新方式。取消不会改预设。","The saved XeSS preset does not match this RC. Pick another method; Cancel leaves it unchanged.");
            };
            open.Click+=(sender,args)=>{try{OpenBundledLossless(ratio.SelectedIndex+2);}catch(Exception ex){MessageBox.Show(d,ex.Message,L("无法打开小黄鸭","Cannot open Lossless Scaling"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
            method.SelectedIndex=m;
            if(m>=2 && current.Length>0){
                int multiplier=current[current.Length-1]-'0';
                int index=multiplier-2;
                if(index>=0 && index<ratio.Items.Count)ratio.SelectedIndex=index;
            }
            d.Controls.AddRange(new Control[]{methodLabel,method,ratioLabel,ratio,hint,open,save,cancel});d.AcceptButton=save;d.CancelButton=cancel;
            if(d.ShowDialog(TopLevelControl??this)!=DialogResult.OK)return;
            string value=FrameProfileValue(method.SelectedIndex,ratio.SelectedIndex);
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
            case 5:if(ratio<0||ratio>2)throw new ArgumentOutOfRangeException("ratio");return "lsfg"+(ratio+2); default:throw new ArgumentOutOfRangeException("method");
        }
    }
    static void SetLsNode(System.Xml.XmlElement parent,string name,string value){
        var e=parent[name];if(e==null){e=parent.OwnerDocument.CreateElement(name);parent.AppendChild(e);}e.InnerText=value;
    }
    static bool PrepareLosslessProfile(string file,string game,int multiplier,bool write){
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
        var exe=FileIn(@"LosslessScaling\LosslessScaling.exe");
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

    const string EnglishGuide=@"LARP v1.2.6-rc.1 (L group prerelease) | Windows NVIDIA

GET STARTED
1. Fully extract the package and run the toolbox beside the LARP folder. Click English or 简体中文 at the top right to switch the toolbox language. This does not change the game menus, subtitles, or messages printed by external scripts.
2. Set the folder of your own game installation containing game_scarlett_master.exe. Start with Series S on 6–12 GB of VRAM; Series X may suit 16 GB or more. The first run needs shader pre-warming. AMD and Intel GPUs require a compatible release.
3. F1 toggles borderless fullscreen; F2 opens subtitle settings; F5 toggles subtitles; F6 toggles the custom HUD; F7 toggles first person; F8 adjusts vehicle camera recentering where supported; F9 opens the built-in performance panel; F10 opens game settings. The Ghost trainer defaults to F4; change the keyboard key or enable hold-RB opening in Trainer settings. Controller opening is off by default.

INPUT AND DISPLAY
Use game settings (the default) to let F10 control bindings, input devices and prompts without a toolbox override. You can still choose GTA5, force controller, or edit a toolbox preset. In the GTA5 preset, the controller's Y action maps to F. Edit Custom lets you change bindings, mouse sensitivity, vertical look and scroll directions. Enter NONE to unbind a key. Custom bindings are kept when switching modes and apply on the next start. Some game prompts may still show controller icons.
The older optional XeSS engine is not compatible with v1.2.6-rc.1; use a different frame generation method on this build.
Frame generation settings are split into method and multiplier. DLSS and FSR provide 2×; MVFG offers 2× / 3× / 4× when supported. External Lossless Scaling is bundled. Selecting LSFG disables in-game frame generation and opens the bundled application at game launch. The toolbox configures a dedicated game profile with the selected 2× / 3× / 4× multiplier, starts it minimized, and automatically captures the windowed or borderless game. Do not enable internal frame generation simultaneously.

MIGRATION AND UPDATES
Close the game and stop pre-warming. In the old toolbox choose Export migration ZIP. In the new toolbox choose Import migration ZIP and select or drop the ZIP. The importer backs up data it replaces. Incompatible pipeline caches are skipped; other matching data is still restored.
Drop an EXE on Update LARP and choose Official update or Import community build. Community import works offline without an official hash or version whitelist. It replaces only the EXE, saves a rollback copy, and does not start the game. Use builds you trust for this Windows NVIDIA base; builds needing different DLLs or shaders need a matching package. Do not mix in DelusionFix. Repair runtime DLLs is separate.
The NVIDIA shader heap is an optional driver setting, not a texture budget; confirm before changing it.

SUBTITLES
Use the author's release page for new downloads:
https://github.com/liusihang/Veyra-LocalizationPlus/releases/tag/v2.2.x-LocalizationPlus-v2
Keep one author-published NVIDIA player ZIP (2.2.2-v2 or 2.2.4-v2) and the matching GameSub-r2-v2 ZIP (or both .001 and .002 parts) in the same folder. Close the game and select the database ZIP or either part in Install subtitles. Keep the files unextracted; allow 15 GB free. The existing subtitle install is retained unless all four libraries load. The legacy complete ZIP still works.
Restart the game after installation. Subtitles are on by default. Use F2 for subtitle position, font size, alignment and timing, or F5 to toggle subtitles and view the confirmation. The pack covers supported radio, lyrics, NPC and police audio.

TRAINER AND DELUXE PATCH
Exit the game and choose Trainer settings to enable or disable the trainer and set its menu key or controller shortcut. Separate trainer action hotkeys are disabled by default to avoid conflicts.

Credit: liusihang / Veyra LocalizationPlus (subtitles), LARP contributors (runtime), 喵喵 (portable package).
";
    const string DGuide=@"DelusionFix v1.7.1 | Windows NVIDIA

GET STARTED
The Support project link at the bottom right opens the bundled page for optional donations or a free GitHub star.
1. Fully extract the package and run the toolbox beside the DelusionFix folder. Click English or 简体中文 at the top right to switch the toolbox language. This does not change the game menus, subtitles, or messages printed by external scripts.
2. Set the folder of your own game installation containing game_scarlett_master.exe. Series S uses less VRAM; Series X is an option if your GPU has headroom. Both respect the resolution selected in F10. The upstream 8 GB label describes its 1080p preset, not a VRAM limit. The first run needs shader pre-warming. AMD and Intel GPUs require a compatible release.
3. F1 toggles borderless fullscreen; F2 opens subtitle settings; F5 toggles subtitles; F6 toggles the custom HUD; F7 toggles first person; F8 adjusts vehicle camera recentering where supported; F9 opens the built-in performance panel; F10 opens game settings. The Ghost trainer defaults to F4; change the keyboard key or enable hold-RB opening in Trainer settings. Controller opening is off by default.

INPUT AND DISPLAY
Use game settings (the default) to let F10 control bindings, input devices and prompts without a toolbox override. You can still choose GTA5, force controller, or edit a toolbox preset. In the GTA5 preset, the controller's Y action maps to F. Edit Custom lets you change bindings, mouse sensitivity, vertical look and scroll directions. Enter NONE to unbind a key. Custom bindings are kept when switching modes and apply on the next start. Some game prompts may still show controller icons.
Frame generation settings are split into method and multiplier. DLSS and FSR provide 2×; MVFG offers 2× / 3× / 4× when supported. External Lossless Scaling is bundled. Selecting LSFG disables in-game frame generation and opens the bundled application at game launch. The toolbox configures a dedicated game profile with the selected 2× / 3× / 4× multiplier, starts it minimized, and automatically captures the windowed or borderless game. Do not enable internal frame generation simultaneously.

MIGRATION AND UPDATES
Close the game and stop pre-warming. In the old toolbox choose Export migration ZIP. In the new toolbox choose Import migration ZIP and select or drop the ZIP. The importer backs up data it replaces. Incompatible pipeline caches are skipped; other matching data is still restored.
Update DelusionFix accepts the official v1.7.0 and v1.7.1 executables when their companion files match this base. v1.7.1 recompiles shaders on the first run. For stock LARP, an unverified EXE, or a different shader set, use the matching full package and import only the compatible data. Repair runtime DLLs accepts the expected original larp2.zip and does not update LARP.
The NVIDIA shader heap is an optional driver setting, not a texture budget; confirm before changing it.

SUBTITLES
Use the author's release page for new downloads:
https://github.com/liusihang/Veyra-LocalizationPlus/releases/tag/v2.2.x-LocalizationPlus-v2
Keep one author-published LocalizationPlus player ZIP and the matching GameSub-r2-v2 ZIP (or both .001 and .002 volumes) in the same folder. NVIDIA users can use either the 2.2.2-v2 or 2.2.4-v2 NVIDIA player. Close the game, then select the player ZIP in Install subtitles. Do not extract the archives; allow 15 GB free. The toolbox verifies the published checksum and tests all four subtitle libraries before replacing an existing install. The legacy complete ZIP still works.
Restart the game after installation. Subtitles are on by default. Use F2 for subtitle position, font size, alignment and timing, or F5 to toggle subtitles and view the confirmation. The pack covers supported radio, lyrics, NPC and police audio.

TRAINER AND DELUXE PATCH
Exit the game and choose Trainer settings to enable or disable the trainer and set its menu key or controller shortcut. Separate trainer action hotkeys are disabled by default to avoid conflicts.

Credit: liusihang / Veyra LocalizationPlus (subtitles), LARP contributors (runtime), 喵喵 (portable package).
";
    void ShowGuide(){
        var file=Path.Combine(root,"使用说明.txt");
        if(!File.Exists(file))throw new FileNotFoundException(L("缺少使用说明.txt，请完整解压便携包。","The guide is missing. Extract the complete portable package."));
        var body=English?(IsD?DGuide:EnglishGuide):File.ReadAllText(file,Encoding.UTF8);
        using(var dialog=new Form{Text=L("使用说明 / 字幕说明","Guide / Subtitles"),ClientSize=new Size(752,600),MinimumSize=new Size(650,450),
            StartPosition=FormStartPosition.CenterParent,BackColor=Bg,ForeColor=Ink,Font=Font}){
            var pane=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(16)};
            pane.RowStyles.Add(new RowStyle(SizeType.Absolute,40));pane.RowStyles.Add(new RowStyle(SizeType.Percent,100));pane.RowStyles.Add(new RowStyle(SizeType.Absolute,49));
            pane.Controls.Add(Caption(L("使用说明   /   字幕说明","Guide / Subtitles"),Accent,14,FontStyle.Bold),0,0);
            var content=new RichTextBox{Dock=DockStyle.Fill,Text=body,ReadOnly=true,DetectUrls=false,BackColor=Surface,ForeColor=Ink,
                Font=new Font("Microsoft YaHei UI",10),BorderStyle=BorderStyle.None,WordWrap=true,ScrollBars=RichTextBoxScrollBars.Vertical};
            pane.Controls.Add(content,0,1);
            var bar=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(0,5,0,0)};
            var first=DialogButton(L("回到开头","Back to top"));var captions=DialogButton(L("跳到字幕章节","Go to subtitles"));var copy=DialogButton(L("复制链接和提取码","Copy link & code"));var done=DialogButton(L("关闭","Close"));
            first.Click+=(s,e)=>{content.Focus();content.Select(0,0);content.ScrollToCaret();};
            captions.Click+=(s,e)=>{
                int at=content.Text.IndexOf(L("字幕下载与安装","SUBTITLES"),StringComparison.Ordinal);
                if(at>=0){content.Focus();content.Select(at,0);content.ScrollToCaret();}
            };
            var url=System.Text.RegularExpressions.Regex.Match(body,@"https://pan\.quark\.cn/[^\s]+");
            var pwd=System.Text.RegularExpressions.Regex.Match(body,L(@"提取码：([a-zA-Z0-9]+)",@"Extraction code: ([a-zA-Z0-9]+)"));
            copy.Enabled=url.Success&&pwd.Success;
            copy.Click+=(s,e)=>{
                try{Clipboard.SetText(url.Value+"\r\n"+L("提取码：","Extraction code: ")+pwd.Groups[1].Value);copy.Text=L("已复制","Copied");}
                catch(System.Runtime.InteropServices.ExternalException){copy.Text=L("剪贴板正忙","Clipboard busy");}
            };
            done.DialogResult=DialogResult.OK;bar.Controls.AddRange(new Control[]{first,captions,copy,done});
            pane.Controls.Add(bar,0,2); dialog.Controls.Add(pane);dialog.CancelButton=done;
            dialog.ShowDialog(TopLevelControl??this);
        }
    }

    void Launch(bool x){
        if(!GameReady()){Configure();if(!GameReady())return;}
        string frame=ReadProfile("framegen-profile.txt");
        if(frame.StartsWith("lsfg"))OpenBundledLossless(frame=="lsfg3"?3:frame=="lsfg4"?4:2);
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
            RunPy(L("导出存档 / 设置 / 缓存","Export saves / settings / cache"),"migration.py",null,"export",d.FileName);
        }
    }
    void Import(string p){
        p=SelectFile(p,".zip");
        if(Confirm(L("导入会替换目标包内有匹配项的整组数据，原数据会先备份。请确认已退出游戏和预热。继续？","Import replaces each matching data group after backing it up. Close the game and stop pre-warming before continuing. Continue?")))
            RunPy(L("导入迁移包","Import migration ZIP"),"migration.py","YES","import",p);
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
    const string TrainerOriginalHash="B896C7E71532DB6FF9BE7F551B8CD5819F69E2B0C44EC0B0F4A814FCC64E2717";
    const int TrainerPadOffset=0x62bf5;
    static readonly byte[] TrainerPadOnBytes={0x75,0x0c,0x81,0xfa,0x00,0x65,0xcd,0x1d};
    static readonly byte[] TrainerPadOffBytes={0xe9,0x71,0x02,0x00,0x00,0x90,0x90,0x90};
    static readonly int[] TrainerKeyOffsets={0x62613,0x6289d,0x628ce,0x6371a,0xcbbf0};
    static readonly byte[] TrainerKeys={0x72,0x73,0x7a,0x7b,0x00};
    string TrainerFile(){
        var on=FileIn(@"mods\ghst-trainer.dll"); var off=on+".disabled";
        if(File.Exists(on)==File.Exists(off))return null;
        return File.Exists(on)?on:off;
    }
    static string TrainerHash(byte[] data){
        using(var sha=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
    }
    static bool At(byte[] data,int offset,byte[] bytes){
        if(offset<0||offset+bytes.Length>data.Length)return false;
        for(int i=0;i<bytes.Length;i++)if(data[offset+i]!=bytes[i])return false;
        return true;
    }
    void ReadTrainerConfig(byte[] data,out byte key,out bool pad){
        if(data.Length<=0xcbbf0)throw new IOException(L("修改器版本不匹配。","Unsupported trainer version."));
        key=data[TrainerKeyOffsets[0]];
        if(Array.IndexOf(TrainerKeys,key)<0)throw new IOException(L("修改器按键不受支持。","Unsupported trainer key."));
        foreach(int at in TrainerKeyOffsets)if(data[at]!=key)throw new IOException(L("按键校验失败。","Key validation failed."));
        if(At(data,TrainerPadOffset,TrainerPadOnBytes))pad=true;
        else if(At(data,TrainerPadOffset,TrainerPadOffBytes))pad=false;
        else throw new IOException(L("手柄设置校验失败。","Controller validation failed."));
        var normal=(byte[])data.Clone();
        foreach(int at in TrainerKeyOffsets)normal[at]=0x73;
        Array.Copy(TrainerPadOnBytes,0,normal,TrainerPadOffset,TrainerPadOnBytes.Length);
        if(TrainerHash(normal)!=TrainerOriginalHash)throw new IOException(L("修改器版本不匹配，未作更改。","Unsupported trainer version; no changes made."));
    }
    string TrainerLabel(){
        bool on=File.Exists(FileIn(@"mods\ghst-trainer.dll"));
        bool off=File.Exists(FileIn(@"mods\ghst-trainer.dll.disabled"));
        return L("修改器设置\n", "Trainer settings\n")+(on==off?L("状态异常","Check files"):on?L("当前：开启","Currently: ON"):L("当前：关闭","Currently: OFF"));
    }
    void ApplyTrainerSettings(bool enabled,byte key,bool pad){
        var running=Process.GetProcessesByName("larp");
        try{if(running.Length>0)throw new IOException(L("请先退出游戏，再修改设置。","Exit the game before changing trainer settings."));}
        finally{foreach(var process in running)process.Dispose();}
        var file=TrainerFile(); if(file==null)throw new IOException(L("修改器文件缺失或重复。","Trainer missing or duplicated."));
        var data=File.ReadAllBytes(file);byte oldKey;bool oldPad;ReadTrainerConfig(data,out oldKey,out oldPad);
        if(Array.IndexOf(TrainerKeys,key)<0)throw new IOException("Unsupported key.");
        bool wasEnabled=String.Equals(Path.GetExtension(file),".dll",StringComparison.OrdinalIgnoreCase);
        if(wasEnabled&&!enabled){
            var binCopy=FileIn(@"bin\mods\ghst-trainer.dll");
            var globalCopy=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"larp\mods\ghst-trainer.dll");
            if(File.Exists(binCopy)||File.Exists(globalCopy))throw new IOException(L("其他位置还有 Ghost 修改器，关闭前请先处理：","Another trainer copy exists; disable it first: ")+(File.Exists(binCopy)?binCopy:globalCopy));
        }
        foreach(int at in TrainerKeyOffsets)data[at]=key;
        Array.Copy(pad?TrainerPadOnBytes:TrainerPadOffBytes,0,data,TrainerPadOffset,TrainerPadOnBytes.Length);
        byte checkKey;bool checkPad;ReadTrainerConfig(data,out checkKey,out checkPad);
        if(checkKey!=key||checkPad!=pad)throw new IOException("Settings verification failed.");
        if(oldKey!=key||oldPad!=pad){
            var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllBytes(temp,data);File.Replace(temp,file,null);}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        if(wasEnabled!=enabled){var target=enabled?file.Substring(0,file.Length-".disabled".Length):file+".disabled";File.Move(file,target);}
        buttons[13].Text=TrainerLabel();
        Say(L("修改器设置已保存，下次启动游戏生效。","Trainer settings saved; applied on next launch."));
    }
    void TrainerSettings(){
        var file=TrainerFile();if(file==null)throw new IOException(L("修改器文件缺失或重复。","Trainer missing or duplicated."));
        byte key;bool pad;ReadTrainerConfig(File.ReadAllBytes(file),out key,out pad);
        bool enabled=String.Equals(Path.GetExtension(file),".dll",StringComparison.OrdinalIgnoreCase);
        using(var d=new Form{Text=L("修改器设置","Trainer settings"),StartPosition=FormStartPosition.CenterParent,
            ClientSize=new Size(500,250),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
            Font=Font,BackColor=Bg,ForeColor=Ink}){
            var enableBox=new CheckBox{Text=L("启用 Ghost 修改器","Enable Ghost trainer"),Checked=enabled,Left=22,Top=20,Width=440,Height=30};
            var label=new Label{Text=L("键盘打开键：","Keyboard menu key:"),Left=22,Top=68,Width=165,Height=30};
            var list=new ComboBox{Left=190,Top=64,Width=270,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Surface,ForeColor=Ink};
            list.Items.AddRange(new object[]{"F3","F4","F11","F12",L("关闭键盘打开键","Disable keyboard key")});list.SelectedIndex=Array.IndexOf(TrainerKeys,key);
            var padBox=new CheckBox{Text=L("长按 RB 打开修改器","Hold RB to open trainer"),Checked=pad,Left=22,Top=112,Width=440,Height=30};
            var hint=new Label{Text=L("设置在下次启动游戏时生效。","Changes apply when the game restarts."),Left=22,Top=151,Width=450,Height=25,ForeColor=Muted};
            var save=new Button{Text=L("保存","Save"),Left=274,Top=193,Width=90,Height=34,DialogResult=DialogResult.OK};
            var cancel=new Button{Text=L("取消","Cancel"),Left=374,Top=193,Width=90,Height=34,DialogResult=DialogResult.Cancel};
            d.Controls.AddRange(new Control[]{enableBox,label,list,padBox,hint,save,cancel});d.AcceptButton=save;d.CancelButton=cancel;
            if(d.ShowDialog(TopLevelControl??this)==DialogResult.OK)ApplyTrainerSettings(enableBox.Checked,TrainerKeys[list.SelectedIndex],padBox.Checked);
        }
    }
    void InstallDlc(){
        var running=Process.GetProcessesByName("larp");
        try{if(running.Length>0)throw new IOException(L("请先关闭游戏，再安装补丁。","Close the game before installing the patch."));}
        finally{foreach(var p in running)p.Dispose();}
        var target=FileIn(@"bin\larp.exe");
        if(!File.Exists(target)||!File.Exists(FileIn("patch_larp.py")))throw new FileNotFoundException(L("找不到程序或补丁脚本。","Executable or patch script missing."));
        RunPy(L("安装豪华版补丁","Install deluxe patch"),"patch_larp.py",null,target);
    }
    string SubtitleFile(string path){
        var ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext!=".zip" && ext!=".001" && ext!=".002"){
            throw new IOException(L("请选择原始 ZIP 或 .001/.002 字幕分卷。","Choose the original ZIP or a .001/.002 subtitle volume."));
        }
        return SelectFile(path,ext);
    }
    void Subtitles(string p){RunPy(L("安装字幕","Install subtitles"),"RadioSub\\install_subtitles.py",null,SubtitleFile(p));}
    void RuntimeZip(string p){
        p=SelectFile(p,".zip");
        if(Confirm(L("只接受预期的原版 larp2.zip，修复会更换包内运行库。继续？","Repair replaces the bundled runtime files and accepts only the expected original larp2.zip. Continue?")))
            RunPy(L("修复运行库","Repair runtime"),"migration.py",null,"runtime",p);
    }
    void RunPy(string label,string script,string input,params string[] values){
        if(!File.Exists(py))throw new FileNotFoundException(L("缺少 Python，请完整解压当前组便携包。","Python is missing. Extract this edition fully."));
        var a=new List<string>{"-B","-X","utf8",FileIn(script)};a.AddRange(values);Run(label,py,a.ToArray(),input);
    }
    async void Run(string label,string exe,string[] values,string input,bool ownGame=false){
        busy=true; languageButton.Enabled=false; foreach(var b in buttons)b.Enabled=false;
        Say(L("开始：","Starting: ")+label);
        OwnedGameJob owned=null;
        try{
            if(ownGame){owned=new OwnedGameJob();gameJob=owned;}
            var info=new ProcessStartInfo(exe,Args(values)){WorkingDirectory=home,UseShellExecute=false,
                CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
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
        finally{if(owned!=null){owned.Dispose();gameJob=null;}busy=false;if(!closingGame&&!IsDisposed){languageButton.Enabled=true;foreach(var b in buttons)b.Enabled=true;RefreshStatus();}}
    }
    internal bool VerifyIntegrated(){
        using(var coopDialog=MakeCoopDialog(new CoopFields())){
            var mode=coopDialog.Controls.Find("CoopMode",true);
            if(mode.Length!=1||((ComboBox)mode[0]).Items.Count!=2||coopDialog.Controls.Find("CoopPeer",true).Length!=1)return false;
            ((ComboBox)mode[0]).SelectedIndex=1;
            if(((TextBox)coopDialog.Controls.Find("CoopKey",true)[0]).Text.Length!=64)return false;
        }
        if(!PrivateCoopAddress("192.168.2.3")||PrivateCoopAddress("8.8.8.8")||PrivateCoopAddress("127.0.0.1"))return false;
        if(Required.Any(f=>!File.Exists(FileIn(f)))||!File.Exists(FileIn("support.html"))||File.Exists(FileIn("invalid.fake")))return false;
        using(var dlg=CreateSupportDialog()){
            var found=dlg.Controls.Find("GitHubStar",true);
            if(found.Length!=1||!object.Equals(found[0].Tag,SupportUrl)||dlg.Controls.Find("SupportHtml",true).Length!=1)return false;
        }
        return supportLink.Text==L("支持项目","Support project") && CheckGameInputDialog() && CustomCheck() && buttons.Count==16 && buttons[15].Text.Contains(L("安装豪华版补丁","Install deluxe patch")) && buttons[14].Name=="CoopPreviewEntry" && ((TableLayoutPanel)buttons[14].Parent).GetRow(buttons[14])==9 && ((TableLayoutPanel)buttons[14].Parent).GetColumn(buttons[14])==0 && ((TableLayoutPanel)buttons[14].Parent).GetColumnSpan(buttons[14])==3 && ((TableLayoutPanel)buttons[14].Parent).GetControlFromPosition(0,8).Text==L("04    联机测试","04    CO-OP PREVIEW")
            && FrameProfileValue(2,0)=="dlss2" && FrameProfileValue(4,IsD?2:4)==(IsD?"mvfg4":"mvfg6")
            && buttons[8].Text.Contains(Family);
    }
}
