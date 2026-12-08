
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

internal sealed class UnifiedHub : Form {
    static readonly Color Bg=Color.FromArgb(13,19,24), Pane=Color.FromArgb(26,37,47),
        Ink=Color.FromArgb(238,246,249), Muted=Color.FromArgb(165,189,200);
    static readonly Color[] Accent={Color.FromArgb(111,237,199),Color.FromArgb(192,176,255),Color.FromArgb(255,183,114)};
    static readonly string[] Home={"LARP","DelusionFix","JAXE"};
    static readonly string[] Names={"LARP · L 组","DelusionFix · D 组","JAXE · AMD"};
    readonly Panel view=new Panel{Dock=DockStyle.Fill};
    readonly Button[] nav=new Button[3];
    readonly Form[] panels=new Form[3];
    readonly string[] paths=new string[3];
    int current=-1;
    internal UnifiedHub(string root) {
        Text="GTA · 三组统一便携工具箱";
        Size=new Size(1020,926);MinimumSize=new Size(810,805);
        StartPosition=FormStartPosition.CenterScreen;BackColor=Bg;ForeColor=Ink;
        Font=new Font("Microsoft YaHei UI",10); AutoScaleMode=AutoScaleMode.Font;
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(UnifiedHub).Assembly.Location);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new Padding(0)};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48)); layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var bar=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Padding=new Padding(24,8,24,0),Margin=new Padding(0)};
        bar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        for(int i=0;i<3;i++){
            paths[i]=Find(root,Home[i],i==2?@"bin\jaxe.exe":@"bin\larp.exe");
            int k=i;
            nav[i]=new Button{Name="Edition"+i,Text=Names[i],Dock=DockStyle.Fill,Margin=new Padding(0,0,8,1),
                FlatStyle=FlatStyle.Flat,BackColor=Pane,ForeColor=Muted,UseVisualStyleBackColor=false,Cursor=Cursors.Hand};
            nav[i].FlatAppearance.BorderColor=Color.FromArgb(66,84,95);
            nav[i].Click+=(s,e)=>SelectEdition(k);
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
            bar.Controls.Add(nav[i],i,0);
        }
        layout.Controls.Add(bar,0,0);layout.Controls.Add(view,0,1);Controls.Add(layout);
        FormClosing+=(s,e)=>{
            if(panels.Any(Working)){
                e.Cancel=true;
                MessageBox.Show(this,"有游戏、JAXE 原生设置或维护任务正在运行。请正常退出或等任务完成，再关闭统一工具箱。",Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
        };
        SelectEdition(0);
    }
    static string Find(string root,string home,string exe){
        var dir=Path.Combine(root,home);
        var bin=Path.Combine(dir,"bin");
        if(!Directory.Exists(dir)||!Directory.Exists(bin))return null;
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0||(File.GetAttributes(bin)&FileAttributes.ReparsePoint)!=0)return null;
        return File.Exists(Path.Combine(dir,exe))?dir:null;
    }
    static bool Working(Form panel){
        var l=panel as Toolbox;if(l!=null)return l.UnifiedWorking;
        var j=panel as JaxeToolbox;if(j!=null)return j.UnifiedWorking;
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
        Place(panels[index]);
        if(index==current)panels[index].Show();else panels[index].Hide();
    }
    Form Create(int index,bool? english=null){
        if(paths[index]==null)return null;
        if(index==2){
            var j=new JaxeToolbox(paths[index]);
            j.OtherEditionBusy=()=>OtherWorks(index); return j;
        }
        var ld=new Toolbox(paths[index],index==1,english);
        ld.OtherEditionBusy=()=>OtherWorks(index);
        ld.SwitchLanguage=(en)=>ReplacePanel(index,ld,en);
        return ld;
    }
    void Place(Form f){
        f.TopLevel=false;f.FormBorderStyle=FormBorderStyle.None;f.ControlBox=false;f.MinimizeBox=false;f.MaximizeBox=false;
        f.MinimumSize=Size.Empty;f.Dock=DockStyle.Fill;f.Margin=new Padding(0);
        view.Controls.Add(f);
    }
    void SelectEdition(int index){
        if(current==index)return;
        for(int i=0;i<3;i++){nav[i].ForeColor=i==index?Accent[i]:Muted;nav[i].BackColor=i==index?Color.FromArgb(38,55,66):Pane;}
        if(current>=0 && panels[current]!=null)panels[current].Hide();
        var notice=view.Controls.Find("Missing",false);
        foreach(var n in notice){view.Controls.Remove(n);n.Dispose();}
        current=index;
        if(panels[index]==null){panels[index]=Create(index); if(panels[index]!=null)Place(panels[index]);}
        if(panels[index]!=null){panels[index].Show();panels[index].BringToFront();}
        else view.Controls.Add(new Label{Name="Missing",Dock=DockStyle.Fill,ForeColor=Muted,TextAlign=ContentAlignment.MiddleCenter,
            Text="未找到 "+Home[index]+" 的运行文件。请检查总入口旁的 "+Home[index]+@"\bin 目录。"});
    }
    int Verify(){
        if(paths.Any(x=>x==null)||paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=3)return 2;
        for(int i=0;i<3;i++){
            SelectEdition(i);
            if(panels[i]==null||panels[i].TopLevel||panels[i].Parent!=view||panels[i].IsDisposed)return 3;
            if(i<2){
                var a=(Toolbox)panels[i];
                if(!a.VerifyIntegrated())return 4;
                ReplacePanel(i,a,!a.UnifiedEnglish);
                if(!((Toolbox)panels[i]).VerifyIntegrated())return 5;
            }else if(!((JaxeToolbox)panels[i]).VerifyIntegrated())return 6;
        }
        var first=panels[0]; SelectEdition(0);
        if(!ReferenceEquals(first,panels[0])||OtherWorks(0))return 7;
        return 0;
    }
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var h=new UnifiedHub(AppDomain.CurrentDomain.BaseDirectory)){
            if(args.Contains("--check"))return h.Verify();
            Application.Run(h);return 0;
        }
    }
}

