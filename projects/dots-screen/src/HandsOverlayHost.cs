using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DotsScreen {
    // A separate STA message loop keeps animation independent of preview/history/UI work.
    public sealed class HandsOverlayHost:IDisposable {
        readonly Thread thread;readonly ManualResetEvent ready=new ManualResetEvent(false);
        Control dispatcher;HandsBorder border;HandsBanner banner;Exception startupError;
        public HandsOverlayHost(){
            thread=new Thread(delegate(){
                try{dispatcher=new Control();var handle=dispatcher.Handle;border=new HandsBorder();banner=new HandsBanner();ready.Set();Application.Run();}
                catch(Exception error){startupError=error;ready.Set();}
                finally{if(banner!=null)banner.Dispose();if(border!=null)border.Dispose();if(dispatcher!=null)dispatcher.Dispose();}
            });thread.IsBackground=true;thread.Name="Dots Hands animation";thread.SetApartmentState(ApartmentState.STA);thread.Start();ready.WaitOne();
            if(startupError!=null)throw new InvalidOperationException("Hands animation could not start.",startupError);
        }
        public void Present(Rectangle bounds){dispatcher.Invoke((Action)delegate{if(border.AnimationError!=null||banner.AnimationError!=null)throw new InvalidOperationException("Hands animation failed.",border.AnimationError??banner.AnimationError);border.Present(bounds);banner.Present(bounds);});}
        public void Hide(){dispatcher.Invoke((Action)delegate{banner.Hide();border.Hide();});}
        public object Diagnostics(){return dispatcher.Invoke((Func<object>)(()=>new{bannerFrames=banner.AnimationFrames,borderFrames=border.AnimationFrames,maxBannerGapMs=banner.MaxFrameGapMs,error=(banner.AnimationError??border.AnimationError)==null?null:(banner.AnimationError??border.AnimationError).Message}));}
        public bool Visible { get {return (bool)dispatcher.Invoke((Func<bool>)(()=>border.Visible&&banner.Visible));} }
        public void Dispose(){if(thread.IsAlive){dispatcher.Invoke((Action)delegate{banner.Hide();border.Hide();Application.ExitThread();});thread.Join(3000);}ready.Dispose();}
    }
}
