using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;

public static class FrameCapture
{
 const int Header=128,Capacity=2048*2048*4;
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
 [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr window);
 static readonly object Gate=new object();
 public static Bitmap Capture(IntPtr window,CancellationToken token,Action<int,string,CancellationToken> load)
 {
  token.ThrowIfCancellationRequested();uint pid;
  if(!IsWindow(window)||GetWindowThreadProcessId(window,out pid)==0||pid==0)throw new InvalidOperationException("无法定位游戏窗口。");
  if(IsIconic(window))throw new InvalidOperationException("请保持游戏窗口非最小化。");
  // Serialized reads avoid two requests mistaking one shared-memory frame for their own.
  lock(Gate){
   string dll=Path.Combine(Path.GetDirectoryName(typeof(FrameCapture).Assembly.Location),"native","bin","TaskbarHeroInputFrameBridge.dll");
   string name="Local\\TaskbarHeroFrame_v1_"+pid;
   MemoryMappedFile map=null;
   try {map=MemoryMappedFile.OpenExisting(name,MemoryMappedFileRights.ReadWrite);}catch(FileNotFoundException){
    load(checked((int)pid),dll,token);var started=Stopwatch.StartNew();
    while(map==null&&started.ElapsedMilliseconds<4000){token.ThrowIfCancellationRequested();try{map=MemoryMappedFile.OpenExisting(name,MemoryMappedFileRights.ReadWrite);}catch(FileNotFoundException){Thread.Sleep(20);}}
   }
   if(map==null)throw new InvalidOperationException("后台窗口采集超时；此窗口尚不能用于后台模式。");
   using(map)using(var view=map.CreateViewAccessor(0,Header+Capacity,MemoryMappedFileAccess.ReadWrite)){
    var clock=Stopwatch.StartNew();int before=view.ReadInt32(8);
    int lastStatus=0;
    view.Write(32,unchecked((uint)Environment.TickCount));
    while(clock.ElapsedMilliseconds<2200){
     token.ThrowIfCancellationRequested();
     if(view.ReadUInt32(0)==0x54424631 && view.ReadUInt32(4)==1 && view.ReadUInt32(12)==pid){
      int seq=view.ReadInt32(8),status=view.ReadInt32(36);
      // Producer errors have no request sequence. A negative status can
      // belong to the previous request while the next frame is being drawn.
      lastStatus=status;
      if((seq&1)==0&&seq!=before&&status==1){
       int w=view.ReadInt32(16),h=view.ReadInt32(20),stride=view.ReadInt32(24);uint tick=view.ReadUInt32(28);
       if(w<=0||h<=0||stride!=(long)w*4||(long)stride*h>Capacity)throw new InvalidOperationException("直接采集画面尺寸无效。");
       byte[] bytes=new byte[stride*h];view.ReadArray(Header,bytes,0,bytes.Length);Thread.MemoryBarrier();
       if(seq!=view.ReadInt32(8)||unchecked((uint)Environment.TickCount-tick)>1000)continue;
       Bitmap bitmap=new Bitmap(w,h,PixelFormat.Format32bppArgb);
       try {var bits=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        try{for(int y=0;y<h;y++)Marshal.Copy(bytes,y*stride,IntPtr.Add(bits.Scan0,y*bits.Stride),stride);}finally{bitmap.UnlockBits(bits);}return bitmap;
       }catch{bitmap.Dispose();throw;}
      }
     }
     if(token.WaitHandle.WaitOne(10))token.ThrowIfCancellationRequested();
    }
    token.ThrowIfCancellationRequested();
    if(lastStatus<0)throw new TimeoutException("等待游戏新画面超时，最后一次采集错误 HRESULT=0x"+lastStatus.ToString("X8")+"。");
    throw new InvalidOperationException("后台窗口采集超时；此窗口尚不能用于后台模式。");
   }
  }
 }
 public static void SaveProof(Image image,string path,ImageFormat format)
 {
  try{using(var buffer=new MemoryStream()){image.Save(buffer,format);File.WriteAllBytes(path,buffer.ToArray());}}
  catch(IOException error){Log(error,"诊断截图写入",path);}
  catch(UnauthorizedAccessException error){Log(error,"诊断截图权限",path);}
  catch(ExternalException error){Log(error,"诊断截图编码",path);}
 }
 public static string ErrorDetail(Exception error){Log(error,"挂机异常","");return error.Message;}
 static void Log(Exception error,string stage,string path){try{File.AppendAllText(Path.Combine(Path.GetDirectoryName(typeof(FrameCapture).Assembly.Location),"异常详情.txt"),DateTimeOffset.Now.ToString("o")+" "+stage+" "+path+Environment.NewLine+error+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}}
}
