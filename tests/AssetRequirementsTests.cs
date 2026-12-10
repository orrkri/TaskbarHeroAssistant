using System;
using System.IO;
internal static class AssetRequirementsTests
{
    static int checks;
    static void Check(bool pass,string message){if(!pass)throw new Exception(message);checks++;Console.WriteLine("PASS "+message);}
    static void Main(){
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets");Directory.CreateDirectory(dir);
        string list=Path.Combine(dir,"required-files.txt");
        Check(RecognitionAssets.Missing()!=null,"missing manifest blocks work");
        File.WriteAllText(list,"# empty list\n");Check(RecognitionAssets.Missing()!=null,"empty manifest blocks work");
        File.WriteAllText(list,"missing-fixture.png\n");Check(RecognitionAssets.Missing()!=null,"missing required file blocks work");
        File.WriteAllText(Path.Combine(dir,"fixture.png"),"synthetic test");File.WriteAllText(list,"fixture.png\n");Check(RecognitionAssets.Missing()==null,"complete imported file list accepted");
        File.WriteAllText(list,"../outside.png\n");Check(RecognitionAssets.Missing()!=null,"asset manifest rejects parent traversal");
        Check(RecognitionAssets.Open("absent-fixture.png")==null,"optional evidence stays unknown without image");
        using(var stream=RecognitionAssets.Open("fixture.png")){Check(stream!=null&&stream.Length>0,"evidence loads from local assets");}
        Console.WriteLine("PASS "+checks+" asset requirement checks");
    }
}
