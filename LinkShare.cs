using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Management;
using System.Threading.Tasks;
using System.Collections.Generic;
using Forms=System.Windows.Forms;

class LinkShare : Window {
 static Brush ColorOf(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
 static Brush ink=ColorOf("#F1F5FF"), muted=ColorOf("#ADBBD1"), blue=ColorOf("#365FD4"), panel=ColorOf("#192438"), bg=ColorOf("#101829");
 static string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LinkShare","inventaire.xml");
 XElement db=new XElement("inventaire");
 StackPanel page=new StackPanel(),side=new StackPanel();
 string client="",site="",view="Postes";
 bool busy;
 static TextBlock Label(string s,double size=15,Brush brush=null){
 return new TextBlock{Text=s,FontSize=size,Foreground=brush??ink,Margin=new Thickness(0,5,0,6),TextWrapping=TextWrapping.Wrap};}
 static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal};}
 static Button Btn(string s,Action click,bool primary=false){
 var b=new Button{Content=s,Foreground=ink,Background=primary?blue:panel,BorderThickness=new Thickness(0),Padding=new Thickness(16,10,16,10),Margin=new Thickness(0,4,8,4),HorizontalContentAlignment=HorizontalAlignment.Left,Cursor=System.Windows.Input.Cursors.Hand};
 b.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border x:Name='box' Background='{TemplateBinding Background}' CornerRadius='8' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='Background' Value='#435987'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
 b.Click+=delegate{try{click();}catch(Exception e){MessageBox.Show(e.Message,"LinkShare");}};return b;}
 static Border Card(UIElement child){return new Border{Child=child,CornerRadius=new CornerRadius(12),Padding=new Thickness(18,12,18,12),Background=panel,Margin=new Thickness(0,6,0,6)};}
 static TextBox Field(string s,double width){return new TextBox{Text=s,Width=width,Padding=new Thickness(9),Background=bg,Foreground=ink,CaretBrush=ink,BorderBrush=ColorOf("#41516D"),Margin=new Thickness(0,4,10,4)};}
 public LinkShare(){
 Title="LinkShare   /   Administration"; Width=1080; Height=740; MinWidth=950;MinHeight=570;Background=bg;FontFamily=new FontFamily("Segoe UI");FontSize=15;WindowStartupLocation=WindowStartupLocation.CenterScreen;
 if(File.Exists(file))db=XElement.Load(file);
 var last=db.Elements().LastOrDefault();if(last!=null){client=(string)last.Attribute("client");site=(string)last.Attribute("site");}
 var dock=new DockPanel();Content=dock;
 var rail=new Border{Child=side,Width=215,Background=ColorOf("#0B1220"),Padding=new Thickness(20,25,12,0)};
 DockPanel.SetDock(rail,Dock.Left);dock.Children.Add(rail);
 page.Margin=new Thickness(30,22,30,30);dock.Children.Add(new ScrollViewer{Content=page,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
 Closing+=(o,e)=>{if(busy){e.Cancel=true;MessageBox.Show("Copie en cours. Attendez la fin du transfert.");}};
 Draw();}
 IEnumerable<XElement> Current(){return db.Elements().Where(x=>(string)x.Attribute("client")==client&&(string)x.Attribute("site")==site);}
 void Save(XElement next){
 Directory.CreateDirectory(Path.GetDirectoryName(file));next.Save(file+".tmp");
 if(File.Exists(file))File.Replace(file+".tmp",file,file+".bak");else File.Move(file+".tmp",file);db=next;}
 void Draw(){
 side.Children.Clear();page.Children.Clear();
 side.Children.Add(Label("◈  LinkShare",24));side.Children.Add(Label("ADMIN   /   0.1",12,muted));
 side.Children.Add(new Border{Height=36});
 foreach(string title in new[]{"Postes","Clients et sites","Partages locaux","Transferts"}){
 string t=title;side.Children.Add(Btn(t,()=>{if(!busy){view=t;Draw();}},view==t));}
 side.Children.Add(new Border{Height=48});side.Children.Add(Label("POSTE LOCAL",11,muted));side.Children.Add(Label(Environment.MachineName));
 page.Children.Add(Label(view=="Partages locaux"?"WINDOWS   /   "+Environment.MachineName:client==""?"INVENTAIRE LOCAL":client+"   /   "+site,13,ColorOf("#7EDAC8")));
 page.Children.Add(Label(view,30));
 if(view=="Partages locaux"){Shares();return;}
 if(view=="Clients et sites"){Sites();return;}
 if(view=="Transferts"){Transfer();return;}
 if(client==""){page.Children.Add(Label("Ajoutez un premier poste pour créer son client et son site.",15,muted));}
 else page.Children.Add(Label(Current().Count()+" poste(s) enregistrés   ·   Inventaire manuel",15,muted));
 var form=new StackPanel();var row=Row();var c=Field(client,205);var s=Field(site,205);var h=Field(Environment.MachineName,205);
 int index=0;
 foreach(var box in new[]{c,s,h}){var col=new StackPanel();col.Children.Add(Label(new[]{"Client","Site","Nom DNS ou IP"}[index++],13,muted));col.Children.Add(box);row.Children.Add(col);}form.Children.Add(row);
 form.Children.Add(Btn("+  Enregistrer le poste",()=>{
 string a=c.Text.Trim(),b=s.Text.Trim(),d=h.Text.Trim();
 if(a==""||b==""||Uri.CheckHostName(d)==UriHostNameType.Unknown)throw new Exception("Renseignez le client, le site et un nom d’hôte ou une IP valide.");
 if(db.Elements().Any(x=>new[]{"client","site","hote"}.Select(k=>(string)x.Attribute(k)).SequenceEqual(new[]{a,b,d},StringComparer.OrdinalIgnoreCase)))throw new Exception("Poste déjà enregistré sur ce site.");
 var next=new XElement(db);next.Add(new XElement("poste",new XAttribute("client",a),new XAttribute("site",b),new XAttribute("hote",d)));Save(next);client=a;site=b;Draw();},true));
 page.Children.Add(Card(form));
 foreach(var x in Current()){
 var item=x;string name=(string)x.Attribute("hote");var r=Row();var l=Label(name,18);l.Width=440;r.Children.Add(l);
 r.Children.Add(Btn("Retirer de la liste",()=>{if(MessageBox.Show("Retirer "+name+" de cet inventaire ?","LinkShare",MessageBoxButton.YesNo)==MessageBoxResult.Yes){Save(new XElement("inventaire",db.Elements().Where(y=>y!=item)));Draw();}}));page.Children.Add(Card(r));}
 }
 void Sites(){
 page.Children.Add(Label("Sélectionnez un site pour afficher ses postes. Les sites sans poste disparaissent de la liste.",15,muted));
 foreach(var group in db.Elements().GroupBy(x=>(string)x.Attribute("client"))){
 page.Children.Add(Label(group.Key,21));
 foreach(var sub in group.GroupBy(x=>(string)x.Attribute("site"))){
 string a=group.Key,b=sub.Key;page.Children.Add(Btn(b+"    ·    "+sub.Count()+" poste(s)",()=>{client=a;site=b;view="Postes";Draw();}));}}
 page.Children.Add(Btn("+  Ajouter depuis Postes",()=>{client=site="";view="Postes";Draw();},true));}
 void Shares(){
 page.Children.Add(Label("Dossiers partagés par ce PC, hors partages administratifs. Lecture seule.",15,muted));
 page.Children.Add(Btn("Actualiser",Draw,true));int count=0;
 try{using(var q=new ManagementObjectSearcher("SELECT Name,Path FROM Win32_Share WHERE Type=0"))
 foreach(ManagementObject x in q.Get()){
 string path=@"\\"+Environment.MachineName+@"\"+x["Name"];var p=new StackPanel();p.Children.Add(Label(path,18));p.Children.Add(Label((string)x["Path"],14,muted));p.Children.Add(Btn("Copier le chemin",()=>Clipboard.SetText(path)));page.Children.Add(Card(p));count++;}
 if(count==0)page.Children.Add(Label("Aucun dossier partagé trouvé."));}catch(Exception e){page.Children.Add(Label(e.Message));}}
 static void Copy(string src,string dest){
 if(File.Exists(dest))throw new IOException("Fichier déjà présent."); string temp=Path.Combine(Path.GetDirectoryName(dest),Guid.NewGuid()+".partial"); bool created=false; try{using(var input=File.OpenRead(src))
 using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
 created=true;input.CopyTo(output);}File.Move(temp,dest);}finally{if(created && File.Exists(temp))File.Delete(temp);}}
 void Transfer(){
 page.Children.Add(Label("Copie vers un dossier local ou un partage SMB accessible avec votre compte Windows. Les fichiers existants sont conservés.",15,muted));
 var paths=new List<string>();var list=Label("Déposez des fichiers ici",17);var zone=Card(list);zone.MinHeight=100;zone.AllowDrop=true;
 Action<string[]> add=items=>{if(busy)return;foreach(string f in items)if(File.Exists(f)&&!paths.Contains(f))paths.Add(f);list.Text=paths.Count==0?"Sélectionnez des fichiers individuels":paths.Count+" fichier(s)\n"+string.Join("\n",paths.Select(x=>Path.GetFileName(x)));};
 zone.Drop+=(o,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))add((string[])e.Data.GetData(DataFormats.FileDrop));};
 page.Children.Add(zone);var row=Row();row.Children.Add(Btn("Choisir des fichiers",()=>{if(busy)return;var dlg=new Microsoft.Win32.OpenFileDialog{Multiselect=true};if(dlg.ShowDialog()==true)add(dlg.FileNames);}));
 row.Children.Add(Btn("Vider",()=>{if(!busy){paths.Clear();add(new string[0]);}}));page.Children.Add(row);
 page.Children.Add(Label(@"Destination   ·   Exemple  \\serveur\partage",14,muted));var target=Field("",480);row=Row();row.Children.Add(target);
 row.Children.Add(Btn("Parcourir",()=>{using(var dlg=new Forms.FolderBrowserDialog())if(dlg.ShowDialog()==Forms.DialogResult.OK)target.Text=dlg.SelectedPath;}));page.Children.Add(row);
 var status=Label("");page.Children.Add(Btn("Copier",async ()=>{
 if(busy)return;string dir=target.Text.Trim();
 if(paths.Count==0||!(dir.StartsWith(@"\\")||System.Text.RegularExpressions.Regex.IsMatch(dir,@"^[A-Za-z]:[\\/]"))){status.Text="Choisissez les fichiers et un chemin absolu.";return;}
 busy=true;row.IsEnabled=false;int ok=0;string errors="";
 try{foreach(string f in paths){status.Text="Copie de "+Path.GetFileName(f);try{await Task.Run(()=>Copy(f,Path.Combine(dir,Path.GetFileName(f))));ok++;}catch(Exception e){errors+="\n"+Path.GetFileName(f)+" — "+e.Message;}}
 status.Text=ok+" / "+paths.Count+" fichier(s) copié(s)."+errors;}
 finally{busy=false;row.IsEnabled=true;}},true));page.Children.Add(status);}
 [STAThread] static int Main(string[] args){
 try{if(args.Length==2&&args[0]=="--test"){
 file=Path.Combine(args[1],"test.xml");var w=new LinkShare();w.Save(XElement.Parse("<inventaire><poste client='A' site='Paris' hote='PC1'/><poste client='B' site='Paris' hote='PC1'/></inventaire>"));
 var v=new LinkShare();if(v.Current().Count()!=1||v.client!="B")return 2;
 v.Sites();v.Transfer();v.Measure(new Size(1080,740));v.UpdateLayout();string dst=file+".copy";Copy(file,dst);if(File.ReadAllText(file)!=File.ReadAllText(dst))return 3;try{Copy(file,dst);return 4;}catch(IOException){}return 0;}
 new Application().Run(new LinkShare());return 0;}catch(Exception e){if(args.Length==2)File.WriteAllText(Path.Combine(args[1],"error.txt"),e.ToString());else MessageBox.Show(e.Message,"LinkShare");return 1;}}
}


