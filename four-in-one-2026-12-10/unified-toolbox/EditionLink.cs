using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
static class EditionLink{
 [STAThread] static int Main(string[] args){
  var here=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
  var folder=Path.GetFileName(here);int edition=folder=="LARP"?0:folder=="DelusionFix"?1:folder=="JAXE"?2:folder=="Darner"?3:-1;
  var target=Path.Combine(Path.GetDirectoryName(here),"打开四组便携工具箱.exe");
  if(edition<0||!File.Exists(target)){MessageBox.Show("请完整解压四组便携工具箱，并从根目录打开。","四组便携工具箱");return 1;}
  if(Array.IndexOf(args,"--check")>=0)return 0;
  Process.Start(new ProcessStartInfo(target,"--edition="+edition){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(target)});return 0;
 }
}
