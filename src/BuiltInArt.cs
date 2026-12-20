using System;
using System.Collections.Generic;
using System.IO;

namespace KOT {
  // Art lives alongside the executable. Keep the shipped files readable for the
  // lifetime of the renderer; the updater replaces them after shutdown.
  internal sealed class BuiltInArt:IDisposable {
    readonly List<FileStream> handles=new List<FileStream>();

    internal static IEnumerable<string> Files(){
      yield return "signature.png";
      foreach(string name in Looks.Files){
        string png=Path.ChangeExtension(name,".png");
        yield return name;
        yield return "background/"+name;
        yield return "underlay/"+name;
        yield return "foreground/"+png;
        yield return "shade/"+png;
        yield return "static/"+png;
        yield return "lockscreen-ring/"+name;
        yield return "stars/"+Path.ChangeExtension(name,".txt");
#if !KOT_PUBLIC_RELEASE
        yield return "lockscreen/"+name;
#endif
      }
      foreach(var b in Backdrop.All)if(!b.Original)yield return "background/"+b.FileName;
      foreach(string name in Characters.Files())yield return name;
    }

    internal BuiltInArt(string root){
      foreach(string name in Files()){
        string relative="assets/"+Looks.ArtPack+"/"+name;
        try{
          string path=root;
          foreach(string part in relative.Split('/')){
            path=Path.Combine(path,part);
            Updates.SafeEntry(path);
          }
          handles.Add(File.OpenRead(path));
        }catch(IOException ex){Diagnostics.Warning("ART_PROTECT",relative,ex);}
        catch(UnauthorizedAccessException ex){Diagnostics.Warning("ART_PROTECT",relative,ex);}
      }
    }

    public void Dispose(){
      foreach(var handle in handles)handle.Dispose();
      handles.Clear();
    }
  }
}
