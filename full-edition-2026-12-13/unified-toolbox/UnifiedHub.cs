
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

internal sealed class UnifiedHub : Form {
    static readonly Color Bg=Color.FromArgb(245,247,249), Pane=Color.White,
        Ink=Color.FromArgb(36,47,55), Muted=Color.FromArgb(101,113,120);
    static readonly Color[] Accent={Color.FromArgb(45,120,91),Color.FromArgb(112,83,152),Color.FromArgb(159,102,37),Color.FromArgb(43,106,151),Color.FromArgb(168,70,94),Color.FromArgb(42,105,106)};
    static readonly Color[] Backgrounds={Color.FromArgb(235,246,239),Color.FromArgb(243,238,249),Color.FromArgb(251,243,229),Color.FromArgb(235,244,251),Color.FromArgb(249,235,239),Color.FromArgb(232,245,245)};
    static readonly string[] Home={"LARP","DelusionFix","JAXE","Darner","MiniXS","VODKA"};
    static readonly string[] Names={"LARP · L 组","Delusion 2.0 · D 组","JAXE · AMD","Darner · Xbox Series","MiniXS","VODKA"};
    readonly Panel view=new Panel{Dock=DockStyle.Fill};
    readonly Button[] nav=new Button[Home.Length];
    TableLayoutPanel editionBar;
    readonly Form[] panels=new Form[Home.Length];
    readonly string[] paths=new string[Home.Length];
    int current=-1;
    readonly string packageRoot;
    readonly Label launchTitle=new Label(), launchNote=new Label();
    readonly Button launchPrimary=new Button(), launchAlt=new Button();
    TableLayoutPanel launchLayout;
    Panel sidebar;
    readonly FlowLayoutPanel categorySidebar=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false};
    readonly LinkLabel guideLink=new LinkLabel(), supportLink=new LinkLabel();
    internal UnifiedHub(string root) {
        packageRoot=root;
        Text="GTA · 工具包";
        Size=new Size(1200,926);MinimumSize=new Size(1050,805);
        StartPosition=FormStartPosition.CenterScreen;BackColor=Bg;ForeColor=Ink;
        Font=new Font("Microsoft YaHei UI",10); AutoScaleMode=AutoScaleMode.Font;
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(UnifiedHub).Assembly.Location);
        var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,220));shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        sidebar=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(239,246,245),Padding=new Padding(14,20,14,14)};
        var sideLayout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Margin=new Padding(0)};
        sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,62));sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));sideLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,0));sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,94));
        var brand=new Label{Text="◈  GTA 工具包",Dock=DockStyle.Fill,Font=new Font(Font.FontFamily,16,FontStyle.Bold),ForeColor=Ink,TextAlign=ContentAlignment.MiddleLeft};
        var groupLabel=new Label{Text="功能分类",Dock=DockStyle.Fill,Font=new Font(Font.FontFamily,9,FontStyle.Bold),ForeColor=Muted,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(5,0,0,0)};
        var bar=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=Home.Length,RowCount=1,Padding=new Padding(16,5,16,3),Margin=new Padding(0),BackColor=Color.FromArgb(239,246,245)};
        editionBar=bar;
        for(int i=0;i<Home.Length;i++){
            paths[i]=Find(root,Home[i],i==5?"vodka.exe":i==4?"MiniXS.exe":i==3?@"bin\darner.exe":(i==2?@"bin\jaxe.exe":(i==1?@"Delusion-2.0\bin\larp.exe":@"bin\larp.exe")));
            int k=i;
            nav[i]=new Button{Name="Edition"+i,Text=new[]{"LARP · L 组","Delusion 2.0 · D 组","JAXE · AMD","Darner · Xbox","MiniXS","VODKA"}[i],Dock=DockStyle.Fill,Margin=new Padding(3,2,3,2),TextAlign=ContentAlignment.MiddleCenter,
                FlatStyle=FlatStyle.Flat,BackColor=sidebar.BackColor,ForeColor=Muted,UseVisualStyleBackColor=false,Cursor=Cursors.Hand,Font=new Font("Microsoft YaHei UI",10)};
            nav[i].FlatAppearance.BorderSize=0;nav[i].FlatAppearance.MouseOverBackColor=Color.FromArgb(220,233,231); RoundControl(nav[i],12);
            nav[i].Click+=(s,e)=>SelectEdition(k);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));bar.Controls.Add(nav[i],i,0);
        }
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new Padding(0)};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,100));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var launch=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=2,Padding=new Padding(22,13,22,13),Margin=new Padding(24,3,24,3),BackColor=Color.White};
        launchLayout=launch;
        launch.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));launch.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,150));launch.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,150));
        launch.RowStyles.Add(new RowStyle(SizeType.Percent,53));launch.RowStyles.Add(new RowStyle(SizeType.Percent,47));
        launchTitle.Dock=DockStyle.Fill;launchTitle.Font=new Font("Microsoft YaHei UI",15,FontStyle.Bold);launchTitle.ForeColor=Ink;launchTitle.TextAlign=ContentAlignment.MiddleLeft;
        launchNote.Dock=DockStyle.Fill;launchNote.Font=new Font("Microsoft YaHei UI",9);launchNote.ForeColor=Muted;launchNote.TextAlign=ContentAlignment.MiddleLeft;
        launch.Controls.Add(launchTitle,0,0);launch.Controls.Add(launchNote,0,1);
        foreach(var btn in new[]{launchPrimary,launchAlt}){btn.Dock=DockStyle.Fill;btn.Margin=new Padding(8,5,0,5);btn.FlatStyle=FlatStyle.Flat;btn.FlatAppearance.BorderSize=0;btn.Cursor=Cursors.Hand;btn.UseVisualStyleBackColor=false;btn.Font=new Font("Microsoft YaHei UI",10,FontStyle.Bold);}
        launchPrimary.BackColor=Accent[0];launchPrimary.ForeColor=Color.White;launchPrimary.FlatAppearance.MouseOverBackColor=Color.FromArgb(72,128,112);
        launchAlt.BackColor=Color.FromArgb(239,242,243);launchAlt.ForeColor=Ink;launchAlt.FlatAppearance.MouseOverBackColor=Color.FromArgb(223,230,229);
        launchPrimary.Click+=(s,e)=>StartCurrent(current==5);launchAlt.Click+=(s,e)=>StartCurrent(true);
        launch.Controls.Add(launchPrimary,1,0);launch.SetRowSpan(launchPrimary,2);launch.Controls.Add(launchAlt,2,0);launch.SetRowSpan(launchAlt,2);
        var footer=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(2,3,0,0),FlowDirection=FlowDirection.TopDown,WrapContents=false};
        guideLink.AutoSize=true;guideLink.Font=new Font(Font.FontFamily,9,FontStyle.Bold);guideLink.LinkBehavior=LinkBehavior.HoverUnderline;guideLink.Margin=new Padding(0,0,0,16);guideLink.LinkClicked+=(s,e)=>OpenInfo(false);
        supportLink.AutoSize=true;supportLink.Text="♡  支持项目 · 点此支持";supportLink.Font=new Font(Font.FontFamily,9,FontStyle.Bold);supportLink.LinkColor=Color.FromArgb(168,66,65);supportLink.VisitedLinkColor=supportLink.LinkColor;supportLink.LinkBehavior=LinkBehavior.HoverUnderline;supportLink.LinkClicked+=(s,e)=>OpenInfo(true);
        footer.Controls.Add(guideLink);footer.Controls.Add(supportLink);
        sideLayout.Controls.Add(brand,0,0);sideLayout.Controls.Add(groupLabel,0,1);sideLayout.Controls.Add(categorySidebar,0,2);sideLayout.Controls.Add(footer,0,4);sidebar.Controls.Add(sideLayout);
        layout.Controls.Add(launch,0,0);layout.Controls.Add(view,0,1);shell.Controls.Add(sidebar,0,0);shell.Controls.Add(layout,1,0);
        var frame=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new Padding(0)};frame.RowStyles.Add(new RowStyle(SizeType.Absolute,55));frame.RowStyles.Add(new RowStyle(SizeType.Percent,100));frame.Controls.Add(bar,0,0);frame.Controls.Add(shell,0,1);Controls.Add(frame);
        FormClosing+=(s,e)=>{
            if(panels.Any(Working)){
                e.Cancel=true;
                MessageBox.Show(this,"有游戏、JAXE 原生设置或维护任务正在运行。请正常退出或等任务完成，再关闭统一工具箱。",Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
        };
        ReloadEditions();
    }
    internal static void RoundControl(Control c,int radius){
        Action apply=()=>{if(c.Width<2||c.Height<2)return;using(var p=new System.Drawing.Drawing2D.GraphicsPath()){int d=radius*2;p.AddArc(0,0,d,d,180,90);p.AddArc(c.Width-d-1,0,d,d,270,90);p.AddArc(c.Width-d-1,c.Height-d-1,d,d,0,90);p.AddArc(0,c.Height-d-1,d,d,90,90);p.CloseFigure();var old=c.Region;c.Region=new Region(p);if(old!=null)old.Dispose();}};
        c.SizeChanged+=(s,e)=>apply();apply();
    }
    internal void RemoveBundleItem(int item,bool english){
        if(item<0||item>=BundlePrune.Relative.Length||(item<4&&item!=current)||(item==6&&current!=4)||(item==7&&current!=5))return;
        BundlePrune.ConfirmAndMove(this,packageRoot,item,english,()=>preparing033||panels.Any(Working),slot=>{
            if(slot<4||slot>=6)ReloadEditions();
            else foreach(var panel in panels)if(panel!=null)BundlePrune.SetAvailability(panel,packageRoot);
        });
    }
    void ReloadEditions(){
        int old=current;
        for(int i=0;i<Home.Length;i++){
            var path=Find(packageRoot,Home[i],i==5?"vodka.exe":i==4?"MiniXS.exe":i==3?@"bin\darner.exe":(i==2?@"bin\jaxe.exe":(i==1?@"Delusion-2.0\bin\larp.exe":@"bin\larp.exe")));
            if(path==null&&panels[i]!=null){view.Controls.Remove(panels[i]);panels[i].Dispose();panels[i]=null;}
            paths[i]=path;
            nav[i].Enabled=path!=null;
        }
        int visible=Math.Max(1,paths.Count(p=>p!=null));
        editionBar.SuspendLayout();
        for(int i=0;i<paths.Length;i++){
            bool installed=paths[i]!=null;
            nav[i].Visible=installed;
            var column=editionBar.ColumnStyles[i];
            column.SizeType=installed?SizeType.Percent:SizeType.Absolute;
            column.Width=installed?100f/visible:0;
        }
        editionBar.ResumeLayout(true);
        if(old>=0&&panels[old]!=null)panels[old].Hide();
        int next=old>=0&&paths[old]!=null?old:Array.FindIndex(paths,p=>p!=null);
        current=-1;
        SelectEdition(Math.Max(0,next));
    }
    static string Find(string root,string home,string exe){
        var dir=Path.Combine(root,home);
        var bin=Path.GetDirectoryName(Path.Combine(dir,exe));
        if(!Directory.Exists(dir)||!Directory.Exists(bin))return null;
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0||(File.GetAttributes(bin)&FileAttributes.ReparsePoint)!=0)return null;
        return File.Exists(Path.Combine(dir,exe))?dir:null;
    }
    static bool Working(Form panel){
        var vodka=panel as VodkaPanel;if(vodka!=null)return vodka.Working;
        var mini=panel as MiniXsPanel;if(mini!=null)return mini.Working;
        var l=panel as Toolbox;if(l!=null)return l.UnifiedWorking;
        var j=panel as JaxeToolbox;if(j!=null)return j.UnifiedWorking;
        var d=panel as DarnerPanel;if(d!=null)return d.UnifiedWorking;
        return false;
    }
    bool OtherWorks(int index){
        return panels.Where((p,i)=>i!=index).Any(Working);
    }
    void ReplacePanel(int index,Toolbox old,bool english){
        string copy=old.UnifiedLog;
        view.Controls.Remove(old);old.Dispose();
        panels[index]=Create(index,english);
        ((Toolbox)panels[index]).UnifiedLog=copy;
        Place(panels[index]);ApplyAccent(panels[index],Accent[index],Backgrounds[index]);
        BundlePrune.SetAvailability(panels[index],packageRoot);
        if(index==current){panels[index].Show();RefreshCategories(panels[index]);}else panels[index].Hide();
    }
    Form Create(int index,bool? english=null){
        if(paths[index]==null)return null;
        if(index==5){var v=new VodkaPanel(paths[index],english);v.OtherBusy=()=>OtherWorks(index);return v;}
        if(index==4){var mini=new MiniXsPanel(paths[index]);mini.OtherBusy=()=>OtherWorks(index);return mini;}
        if(index==3){var d=new DarnerPanel(paths[index]);d.OtherEditionBusy=()=>OtherWorks(index);return d;}
        if(index==2){
            var j=new JaxeToolbox(paths[index]);
            j.OtherEditionBusy=()=>OtherWorks(index);j.CategoryChanged=()=>{BundlePrune.SetAvailability(j,packageRoot);if(current==index)RefreshCategories(j);}; return j;
        }
        var ld=new Toolbox(paths[index],index==1,english);
        ld.OtherEditionBusy=()=>OtherWorks(index);
        ld.SwitchLanguage=(en)=>ReplacePanel(index,ld,en);
        return ld;
    }
    internal void ReloadMiniXs(){var old=panels[4];if(old!=null){view.Controls.Remove(old);old.Dispose();panels[4]=null;}current=-1;SelectEdition(4);}
    internal void ReloadVodka(bool english){var old=panels[5];if(old!=null){view.Controls.Remove(old);old.Dispose();}panels[5]=Create(5,english);Place(panels[5]);current=-1;SelectEdition(5);}
    void Place(Form f){
        f.TopLevel=false;f.FormBorderStyle=FormBorderStyle.None;f.ControlBox=false;f.MinimizeBox=false;f.MaximizeBox=false;
        f.MinimumSize=Size.Empty;f.Dock=DockStyle.Fill;f.Margin=new Padding(0);
        view.Controls.Add(f);
    }
    void SelectEdition(int index){
        if(current==index)return;
        for(int i=0;i<Home.Length;i++){nav[i].ForeColor=i==index?Accent[i]:Ink;nav[i].BackColor=i==index?Color.FromArgb(218,232,230):sidebar.BackColor;}
        if(current>=0 && panels[current]!=null)panels[current].Hide();
        var notice=view.Controls.Find("Missing",false);
        foreach(var n in notice){view.Controls.Remove(n);n.Dispose();}
        current=index;
        launchPrimary.Enabled=paths[index]!=null;launchAlt.Enabled=paths[index]!=null;
        guideLink.Text="ⓘ  使用说明 · 点击查看";guideLink.LinkColor=Accent[index];guideLink.VisitedLinkColor=Accent[index];
        launchTitle.Text=new[]{"开始游戏 · LARP","开始游戏 · Delusion 2.0","开始游戏 · JAXE","开始游戏 · Darner","开始游戏 · MiniXS","开始游戏 · VODKA"}[index];
        launchNote.Text=new[]{"选择适合设备的启动模式","打开新版启动器，设置完成后开始","打开 JAXE 启动器，调整画面与输入","使用 Darner 的独立设置与存档","独立存档、管线与插帧配置","独立配置、存档与管线"}[index];
        launchPrimary.Text=index==5?"启动游戏":(index==0||index==4)?"启动 Series S":index==3?"启动 Darner":"打开启动器";
        launchAlt.Visible=index==0||index==4;launchAlt.Text="启动 Series X";launchLayout.ColumnStyles[2].Width=(index==0||index==4)?150:0;launchPrimary.BackColor=Accent[index];BackColor=Backgrounds[index];view.BackColor=Backgrounds[index];
        if(panels[index]==null){panels[index]=Create(index); if(panels[index]!=null)Place(panels[index]);}
        RefreshCategories(panels[index]);
        if(panels[index]!=null){BundlePrune.SetAvailability(panels[index],packageRoot);ApplyAccent(panels[index],Accent[index],Backgrounds[index]);panels[index].Show();panels[index].BringToFront();var toolbox=panels[index] as Toolbox;if(toolbox!=null)toolbox.ResetVisualScroll();}
        else{
            launchTitle.Text="当前没有可启动的项目";
            launchNote.Text="可从包外「便携工具箱已移除」恢复，参考「使用说明.txt」。";
            view.Controls.Add(new Label{Name="Missing",Dock=DockStyle.Fill,ForeColor=Muted,TextAlign=ContentAlignment.MiddleCenter,
                Text="项目已移除或文件不完整。"});
        }
    }
    void RefreshCategories(Form panel){
        foreach(Control old in categorySidebar.Controls.Cast<Control>().ToArray())old.Dispose();
        if(panel==null)return;
        var titles=CategoryList.Titles(panel);var links=new List<Button>();
        for(int n=0;n<titles.Length;n++){
            int choice=n;var item=new Button{Text="  "+titles[n],Width=188,Height=42,Margin=new Padding(0,2,0,2),TextAlign=ContentAlignment.MiddleLeft,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,Cursor=Cursors.Hand,Font=new Font(Font.FontFamily,9),BackColor=sidebar.BackColor,ForeColor=Ink};
            item.FlatAppearance.BorderSize=0;item.FlatAppearance.MouseOverBackColor=Color.FromArgb(220,233,231);RoundControl(item,10);links.Add(item);categorySidebar.Controls.Add(item);
            item.Click+=(sender,e)=>{CategoryList.Select(panel,choice);for(int k=0;k<links.Count;k++){links[k].BackColor=k==choice?Color.FromArgb(218,232,230):sidebar.BackColor;links[k].ForeColor=k==choice?Accent[current]:Ink;}};
        }
        if(links.Count>0){CategoryList.Select(panel,0);links[0].BackColor=Color.FromArgb(218,232,230);links[0].ForeColor=Accent[current];}
    }
    internal static void ApplyGroupTheme(Control control,int index){ApplyAccent(control,Accent[index],Backgrounds[index]);}
    static void ApplyAccent(Control control,Color accent,Color background){
        if(control.ForeColor.ToArgb()==Color.FromArgb(224,201,153).ToArgb())control.ForeColor=accent;
        if(control is Form||control is Panel||control is TableLayoutPanel||control is Button){
            if(control.BackColor.ToArgb()==Color.FromArgb(245,247,249).ToArgb())control.BackColor=background;
        }
        foreach(Control child in control.Controls)ApplyAccent(child,accent,background);
    }

    const string Archive033Hash="D218F817500D69B005FE09982306DFB8401D515E3553BF559737E392FEC51318";
    bool preparing033;
    static void RequireReal033(string p){
        if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("033 路径不能使用符号链接。");
    }
    static bool Ready033(string folder){
        var exe=Path.Combine(folder,"033安装卸载器.exe");
        var manifest=Path.Combine(folder,@"033\payload\manifest.json");
        if(!Directory.Exists(folder)||!File.Exists(exe)||!File.Exists(manifest))return false;
        foreach(var p in new[]{folder,exe,Path.Combine(folder,"033"),Path.Combine(folder,@"033\payload"),manifest})RequireReal033(p);
        return true;
    }
    static readonly object Gate033=new object();
    static System.Diagnostics.ProcessStartInfo StartInfo033(string root,bool prepare=true){
        lock(Gate033){
            string folder=Path.GetFullPath(root);
            RequireReal033(folder);
            foreach(string segment in new[]{"统一工具箱源码","共享组件","033-V7.0.6"}){
                folder=Path.Combine(folder,segment);
                if(!Directory.Exists(folder))throw new DirectoryNotFoundException("找不到 033 组件，请完整解压便携包。");
                RequireReal033(folder);
            }
            if(!Ready033(folder)){
                var archive=Path.Combine(folder,"033-V7.0.6.zip");
                folder=Path.Combine(folder,"已解压");
                if(Directory.Exists(folder))RequireReal033(folder);
                if(!Ready033(folder)){
                    if(Directory.Exists(folder)||File.Exists(folder))throw new IOException("033 解压目录不完整，未覆盖。");
                    if(!File.Exists(archive))throw new FileNotFoundException("缺少内置 033 ZIP，请完整解压便携包。");
                    RequireReal033(archive);
                    if(prepare)Extract033(archive,folder);
                }
            }
            return new System.Diagnostics.ProcessStartInfo(Path.Combine(folder,"033安装卸载器.exe")){WorkingDirectory=folder,UseShellExecute=true};
        }
    }
    static void Extract033(string archive,string destination){
        var stage=Path.Combine(Path.GetDirectoryName(destination),".033-"+Guid.NewGuid().ToString("N"));
        try{
            using(var input=File.Open(archive,FileMode.Open,FileAccess.Read,FileShare.Read)){
                using(var sha=System.Security.Cryptography.SHA256.Create()){
                    if(BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=Archive033Hash)throw new IOException("内置 033 ZIP 校验失败。");
                }
                input.Position=0;
                Directory.CreateDirectory(stage);
                using(var zip=new System.IO.Compression.ZipArchive(input,System.IO.Compression.ZipArchiveMode.Read)){
                    long total=0;var seen=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach(var entry in zip.Entries){
                        var parts=entry.FullName.Split('/');
                        if(parts.Any(p=>p.Length==0||p=="."||p==".."||p.EndsWith(".")||p.EndsWith(" ")||p.IndexOfAny(Path.GetInvalidFileNameChars())>=0))throw new IOException("033 ZIP 包含无效路径。");
                        var file=Path.GetFullPath(Path.Combine(stage,Path.Combine(parts)));
                        if(!file.StartsWith(stage+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!seen.Add(file))throw new IOException("033 ZIP 文件路径冲突。");
                        total=checked(total+entry.Length);
                        if(total>1024L*1024*1024)throw new IOException("033 ZIP 展开过大。");
                        Directory.CreateDirectory(Path.GetDirectoryName(file));
                        using(var src=entry.Open())using(var dst=File.Open(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))src.CopyTo(dst);
                    }
                }
            }
            if(!Ready033(stage))throw new IOException("033 解压后缺少启动所需文件。");
            Directory.Move(stage,destination);
        }finally{
            if(Directory.Exists(stage)){try{Directory.Delete(stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
    internal async void Open033(bool english){
        if(preparing033)return;
        if(panels.Any(Working)){
            MessageBox.Show(this,english?"Close the game and wait for maintenance to finish before opening the 033 installer.":"请先退出游戏并等维护任务结束，再打开 033 安装卸载器。",Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            return;
        }
        preparing033=true;
        string prev=Text; var saved033=new System.Collections.Generic.Dictionary<Control,string>();
        try{
                        var folder=Path.Combine(packageRoot,@"统一工具箱源码\共享组件\033-V7.0.6");
            bool extracting=!Ready033(folder)&&!Ready033(Path.Combine(folder,"已解压"));
            var buttons=extracting?Controls.Find("Open033Window",true).Where(c=>c.Visible).ToArray():new Control[0];
            string notice=english?"Extracting 033, please wait…":"正在解压 033，请稍候…";
            if(extracting)Text=notice;
            foreach(var button in buttons){saved033[button]=button.Text;button.Text=notice;button.Enabled=false;}
            UseWaitCursor=true;
            var info=await System.Threading.Tasks.Task.Run(()=>StartInfo033(packageRoot));
            if(!IsDisposed&&!panels.Any(Working)){using(var proc=System.Diagnostics.Process.Start(info)){}}
        }
        catch(Exception ex){if(!IsDisposed)MessageBox.Show(this,(english?"Could not open the 033 installer: ":"打开 033 窗口失败：")+ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{preparing033=false;if(!IsDisposed){Text=prev;UseWaitCursor=false;foreach(var saved in saved033){if(!saved.Key.IsDisposed){saved.Key.Text=saved.Value;saved.Key.Enabled=true;}}}}
    }
    void OpenInfo(bool support){
        if(current<0||panels[current]==null)return;
        try{var vodka=panels[current] as VodkaPanel;if(vodka!=null){if(support)vodka.Support();else vodka.Guide();return;}var mini=panels[current] as MiniXsPanel;if(mini!=null){if(support)mini.Support();else mini.Guide();return;}var l=panels[current] as Toolbox;if(l!=null){if(support)l.UnifiedSupport();else l.UnifiedGuide();return;}
            var j=panels[current] as JaxeToolbox;if(j!=null){if(support)j.UnifiedSupport();else j.UnifiedGuide();return;}
            var d=panels[current] as DarnerPanel;if(d!=null){if(support)d.UnifiedSupport();else d.UnifiedGuide();}
        }catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    void StartCurrent(bool alternate){
        if(current<0||panels[current]==null)return;
        var vodka=panels[current] as VodkaPanel;if(vodka!=null){vodka.Launch(alternate);return;}
        var mini=panels[current] as MiniXsPanel;if(mini!=null){mini.Launch(alternate);return;}
        var l=panels[current] as Toolbox;if(l!=null){l.UnifiedStart(alternate);return;}
        var j=panels[current] as JaxeToolbox;if(j!=null){j.UnifiedStart();return;}
        var d=panels[current] as DarnerPanel;if(d!=null)d.UnifiedStart();
    }
    internal static bool CheckRemovalRoutes(Control panel,int index){
        return CategoryList.HasUniquePageButton(panel,1,"RemoveBundle4")&&
               CategoryList.HasUniquePageButton(panel,1,"RemoveBundle5")&&
               CategoryList.HasUniquePageButton(panel,4,"RemoveBundle"+(index==5?7:index==4?6:index))&&
               Enumerable.Range(0,4).Where(i=>i!=index).All(i=>panel.Controls.Find("RemoveBundle"+i,true).Length==0);
    }
    int Verify(){
        if(Controls.Find("ManageBundle",true).Length!=0)return 14;
        if(Directory.Exists(Path.Combine(packageRoot,BundlePrune.Relative[4])))try{
            var info=StartInfo033(packageRoot,false);
            if(!info.UseShellExecute||info.Arguments.Length!=0||Path.GetDirectoryName(info.FileName)!=info.WorkingDirectory)return 13;
        }catch(Exception){return 13;}
        if(paths.Where(x=>x!=null).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Count(x=>x!=null))return 2;
        for(int i=0;i<Home.Length;i++){
            if(paths[i]==null){if(nav[i].Enabled||editionBar.ColumnStyles[i].SizeType!=SizeType.Absolute||editionBar.ColumnStyles[i].Width!=0)return 2;continue;}
            if(editionBar.ColumnStyles[i].SizeType!=SizeType.Percent||!nav[i].Enabled)return 2;
            SelectEdition(i);
            if(panels[i]==null||panels[i].TopLevel||panels[i].Parent!=view||panels[i].IsDisposed)return 3;
            if(!CategoryList.HasUniquePageButton(panels[i],1,"Open033Window"))return 12;
            if(!CheckRemovalRoutes(panels[i],i))return 14;
            if(i<=2&&!CategoryList.HasUniquePageButton(panels[i],2,NetEaseRadio.ButtonName))return 25;
            if((i<=2||i==5)&&!CategoryList.HasUniquePageButton(panels[i],4,CacheMaintenance.ButtonName))return 29;
            if(i<=2&&!CategoryList.HasUniquePageButton(panels[i],2,"QQRadioEntry"))return 30;
            if(i==1&&!CategoryList.HasUniquePageButton(panels[i],1,"DelusionCustomControls"))return 31;
            var importer=panels[i].Controls.Find("PoliceImport",true);
            if(importer.Length!=0||panels[i].Controls.Find("ClassicCaptionSource",true).Length!=0)return 11;
            var categories=CategoryList.Titles(panels[i]);if(categories.Length<3||categorySidebar.Controls.Count!=categories.Length)return 9;
            CategoryList.Select(panels[i],categories.Length-1);if(CategoryList.Selected(panels[i])!=categories.Length-1)return 10;CategoryList.Select(panels[i],0);
            if(i<2){
                var a=(Toolbox)panels[i];
                if(!a.VerifyIntegrated())return 4;
                ReplacePanel(i,a,!a.UnifiedEnglish);
                if(!((Toolbox)panels[i]).VerifyIntegrated())return 5;
                if(!CategoryList.HasUniquePageButton(panels[i],1,"Open033Window")||!CheckRemovalRoutes(panels[i],i))return 12;
            }else if(i==2){if(!((JaxeToolbox)panels[i]).VerifyIntegrated())return 6;}
            else if(i==3&&!((DarnerPanel)panels[i]).VerifyIntegrated())return 8;
            else if(i==4){if(!((MiniXsPanel)panels[i]).VerifyLayout())return 20;
                using(var zh=new MiniXsPanel(paths[i],false))using(var en=new MiniXsPanel(paths[i],true)){if(!zh.VerifyLayout()||!en.VerifyLayout())return 21;}}
            else if(i==5){using(var zh=new VodkaPanel(paths[i],false))using(var en=new VodkaPanel(paths[i],true)){if(!zh.VerifyLayout()||!en.VerifyLayout())return 22;}}
        }
        int index=Array.FindIndex(paths,p=>p!=null);
        if(index<0)return launchPrimary.Enabled?7:0;
        var first=panels[index]; SelectEdition(index);
        if(!ReferenceEquals(first,panels[index])||OtherWorks(index))return 7;
        return 0;
    }
    int VerifyVisibility(){
        if(!BundlePrune.ChoiceIds(8,5,5,false).SequenceEqual(new[]{0,1,2,3,4,6,7})||
           !BundlePrune.ChoiceIds(5,1,3,false).SequenceEqual(new[]{0,4})||
           !BundlePrune.ChoiceIds(7,1,3,false).SequenceEqual(new[]{0,4,5,6}))return 15;
        if(!VodkaPanel.FrameChoices(false).SequenceEqual(new[]{"game","off","dlss2","dlss3","dlss4","fsr2","xess2","xess3","xess4"})||!VodkaPanel.FrameChoices(true).Skip(9).SequenceEqual(new[]{"lsfg2","lsfg3","lsfg4"}))return 25;
        bool expected033=Directory.Exists(Path.Combine(packageRoot,BundlePrune.Relative[4]));
        bool expectedLS=File.Exists(Path.Combine(packageRoot,BundlePrune.Relative[5],"LosslessScaling.exe"));
        Opacity=0;ShowInTaskbar=false;Show();
        try{
            for(int i=0;i<nav.Length;i++)if(nav[i].Visible!=(paths[i]!=null))return 16;
            for(int i=0;i<paths.Length;i++){
                if(paths[i]==null)continue;
                SelectEdition(i);
                if(i==5&&(launchPrimary.Text!="启动游戏"||launchAlt.Visible||launchLayout.ColumnStyles[2].Width!=0))return 32; CategoryList.Select(panels[i],1);
                foreach(var name in new[]{"Open033Window","RemoveBundle4"})
                    if(panels[i].Controls.Find(name,true).Single().Visible!=expected033)return 17;
                if(panels[i].Controls.Find("RemoveBundle5",true).Single().Visible!=expectedLS)return 18;
                if((i==2||i==5)&&panels[i].Controls.Find("OpenBundledLossless",true).Single().Visible!=expectedLS)return 19;
            }
        }finally{Hide();}
        return 0;
    }
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var h=new UnifiedHub(AppDomain.CurrentDomain.BaseDirectory)){
            if(args.Contains("--check")){int rc=h.Verify();return rc==0?h.VerifyVisibility():rc;}
            foreach(var arg in args){int i;if(arg.StartsWith("--edition=")&&int.TryParse(arg.Substring(10),out i)&&i>=0&&i<Home.Length)h.SelectEdition(i);}
            Application.Run(h);return 0;
        }
    }
}


internal static class CategoryList {
    static string IconFor(string text){
        if(text.Contains("导出")||text.Contains("备份")||text.Contains("Export")||text.Contains("Back up"))return "↑";
        if(text.Contains("导入")||text.Contains("安装")||text.Contains("Import")||text.Contains("Install"))return "↓";
        if(text.Contains("目录")||text.Contains("文件夹")||text.Contains("folder"))return "▣";
        if(text.Contains("日志")||text.Contains("记录")||text.Contains("log"))return "≡";
        if(text.Contains("画面")||text.Contains("超分")||text.Contains("帧")||text.Contains("graphics"))return "◈";
        if(text.Contains("字幕")||text.Contains("Subtitle"))return "▤";
        if(text.Contains("联机")||text.Contains("Co-op"))return "◎";
        if(text.Contains("更新")||text.Contains("发布")||text.Contains("release"))return "↗";
        return "◇";
    }
    internal static void StyleItem(Button b){
        b.Text=b.Text.Replace("\n","  ·  ");b.Margin=new Padding(3,5,10,5);b.Padding=new Padding(31,0,7,0);b.Dock=DockStyle.None;b.Width=230;b.Height=62;
        b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.BackColor=Color.White;b.UseVisualStyleBackColor=false;b.Cursor=Cursors.Hand;
        b.FlatAppearance.MouseOverBackColor=Color.FromArgb(240,247,246);b.FlatAppearance.MouseDownBackColor=Color.FromArgb(228,239,237);
        UnifiedHub.RoundControl(b,9);
        b.Paint+=(sender,e)=>{
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var path=new System.Drawing.Drawing2D.GraphicsPath())using(var pen=new Pen(Color.FromArgb(208,221,219))){
                int d=18,w=b.Width-1,h=b.Height-1;path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);path.CloseFigure();e.Graphics.DrawPath(pen,path);
            }
            using(var font=new Font("Segoe UI Symbol",11,FontStyle.Regular))using(var brush=new SolidBrush(Color.FromArgb(89,112,120)))e.Graphics.DrawString(IconFor(b.Text),font,brush,9,(b.Height-font.Height)/2f);
        };
    }
    sealed class State { internal int selected=-1; internal readonly System.Collections.Generic.List<Action> selections=new System.Collections.Generic.List<Action>(); internal FlowLayoutPanel nav; internal Panel host; internal readonly System.Collections.Generic.List<Button> tabs=new System.Collections.Generic.List<Button>(); internal readonly System.Collections.Generic.List<FlowLayoutPanel> pages=new System.Collections.Generic.List<FlowLayoutPanel>(); }
    static State FindState(Control control){var grid=control as TableLayoutPanel;if(grid!=null&&grid.Tag is State)return (State)grid.Tag;foreach(Control child in control.Controls){var state=FindState(child);if(state!=null)return state;}return null;}
    internal static bool HasUniquePageButton(Control panel,int page,string name){
        var state=FindState(panel);
        var found=panel.Controls.Find(name,true);
        return state!=null&&page>=0&&page<state.pages.Count&&found.Length==1&&
            found[0] is Button&&found[0].Parent==state.pages[page];
    }
    internal static void AddExtra(Control panel,int page,Button button){
        var state=FindState(panel);
        if(state!=null&&page>=0&&page<state.pages.Count){StyleItem(button);state.pages[page].Controls.Add(button);}
        else button.Dispose();
    }
    internal static void EnablePageScroll(Control panel){var state=FindState(panel);if(state!=null)foreach(var page in state.pages)page.AutoScroll=true;}
    internal static int Selected(Control panel){var state=FindState(panel);return state==null?-1:state.selected;}
    internal static string[] Titles(Control panel){var state=FindState(panel);return state==null?new string[0]:state.tabs.Select(x=>x.Text).ToArray();}
    internal static void Select(Control panel,int index){var state=FindState(panel);if(state!=null&&index>=0&&index<state.selections.Count)state.selections[index]();}
    internal static void Add(TableLayoutPanel grid,ref int row,string title,IEnumerable<Button> buttons,Font font,bool first){
        var state=grid.Tag as State;
        if(state==null){
            state=new State();grid.Tag=state;grid.AutoSize=false;grid.Dock=DockStyle.Fill;
            state.nav=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0),BackColor=Color.FromArgb(245,247,249)};
            state.host=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0),BackColor=Color.FromArgb(245,247,249)};
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute,0));grid.Controls.Add(state.nav,0,row++);
            grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));grid.Controls.Add(state.host,0,row++);
        }else{grid.RowStyles.Add(new RowStyle(SizeType.Absolute,0));grid.RowStyles.Add(new RowStyle(SizeType.Absolute,0));row+=2;}
        var page=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),WrapContents=true,FlowDirection=FlowDirection.LeftToRight,BackColor=Color.FromArgb(245,247,249),Visible=false};
        foreach(var b in buttons){StyleItem(b);page.Controls.Add(b);}state.host.Controls.Add(page);state.pages.Add(page);
        var tab=new Button{Text=title,Dock=DockStyle.None,Width=145,Height=39,Margin=new Padding(0,0,5,0),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(245,247,249),ForeColor=Color.FromArgb(63,83,94),Font=new Font(font.FontFamily,9,FontStyle.Bold),Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        tab.FlatAppearance.BorderSize=0;tab.FlatAppearance.MouseOverBackColor=Color.FromArgb(225,233,237);state.nav.Controls.Add(tab);state.tabs.Add(tab);
        int index=state.tabs.Count-1;Action select=()=>{state.selected=index;for(int i=0;i<state.pages.Count;i++){state.pages[i].Visible=i==index;state.tabs[i].BackColor=i==index?Color.White:Color.FromArgb(245,247,249);state.tabs[i].ForeColor=i==index?Color.FromArgb(35,95,120):Color.FromArgb(63,83,94);}state.pages[index].BringToFront();};
        state.selections.Add(select);tab.Click+=(sender,e)=>select();if(first)select();
    }
}
