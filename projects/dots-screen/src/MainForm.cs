using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Forms;

namespace DotsScreen {
    public sealed class MainForm:Form {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(api!=null)api.StopHotkeyRegistered=RegisterHotKey(Handle,73,0x4003,0x7B);}
        protected override void OnHandleDestroyed(EventArgs e){UnregisterHotKey(Handle,73);if(api!=null)api.StopHotkeyRegistered=false;base.OnHandleDestroyed(e);}
        protected override void WndProc(ref Message message){if(message.Msg==0x312&&message.WParam.ToInt32()==73&&api!=null){api.StopHands("hotkey");SaveSettings();}base.WndProc(ref message);}
        readonly CaptureEngine engine; readonly CaptureApi api;
        readonly CursorSuppression systemCursor=new CursorSuppression();
        readonly HandsOverlayHost handsOverlays=new HandsOverlayHost();readonly EscapeCancel escapeCancel;readonly Timer handsVisualTimer=new Timer();
        bool updatingHandsVisuals;
        void UpdateHandsVisuals(){
            if(updatingHandsVisuals)return;updatingHandsVisuals=true;
            try{api.ExpireHandsActivity();var state=api.HandsActivity;var display=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==state.Item1);
                if(api.Enabled&&state.Item2>DateTime.UtcNow&&display!=null){if(!escapeCancel.Available)throw new InvalidOperationException("Escape cancellation is unavailable. Restart Dots Body before using Hands.");escapeCancel.Enabled=true;api.HandsVisualError=null;handsOverlays.Present(display.Bounds);systemCursor.HideSystem();}
                else{escapeCancel.Enabled=false;systemCursor.Restore();handsOverlays.Hide();}
            }catch(Exception error){escapeCancel.Enabled=false;api.HandsVisualError=error.Message;api.StopHands("visual_error");try{systemCursor.Restore();}catch{}handsOverlays.Hide();}
            finally{api.HandsBorderVisible=handsOverlays.Visible;api.HandsPointerVisible=systemCursor.Hidden;api.SystemCursorHidden=systemCursor.Hidden;api.HandsBannerVisible=handsOverlays.Visible;api.EscapeCancelReady=escapeCancel.Available&&escapeCancel.Enabled;updatingHandsVisuals=false;}
        }
        readonly ComboBox displays=new ComboBox(),budget=new ComboBox(),retention=new ComboBox();
        readonly Label state=new Label(),connection=new Label(),timestamp=new Label(),utc=new Label(),frameInfo=new Label(),bufferValue=new Label(),budgetValue=new Label(),cadenceValue=new Label(),accessValue=new Label();
        readonly VisionCanvas canvas=new VisionCanvas(); readonly ListView history=new ListView(); readonly ImageList thumbs=new ImageList();
        readonly CheckBox agent=new CheckBox(); readonly System.Windows.Forms.Timer refresh=new System.Windows.Forms.Timer();
        readonly ActionButton capture=new ActionButton(),viewButton=new ActionButton(),historyButton=new ActionButton(),zoomButton=new ActionButton();
        readonly NotifyIcon tray=new NotifyIcon();
        readonly ToolStripMenuItem trayCapture=new ToolStripMenuItem();
        bool exiting;
        Frame selected,presentedFrame; bool live=true,rendering,renderPending,thumbnailsBusy,updatingHistorySelection; string mode="view",presentedMode="view",lastId; Rectangle crop; Screen[] screens;
        public MainForm(CaptureEngine captureEngine,CaptureApi captureApi){
            engine=captureEngine;api=captureApi;escapeCancel=new EscapeCancel(delegate{api.Input.Stop();api.StopHands("escape");});Text="Dots Body";Name="DotsScreen";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var menu=new ContextMenuStrip();menu.Items.Add("Open Dots Body",null,delegate{ShowWorkspace();});
            trayCapture.Click+=delegate{if(engine.Running)engine.Pause();else engine.Start();api.PersistCaptureState();UpdateStatus();};menu.Items.Add(trayCapture);
            menu.Items.Add("Stop Hands",null,delegate{api.StopHands();SaveSettings();});menu.Items.Add(new ToolStripSeparator());menu.Items.Add("Exit Dots Body",null,delegate{exiting=true;Close();});
            tray.Icon=Icon;tray.Text="Dots Body";tray.ContextMenuStrip=menu;tray.Visible=true;tray.DoubleClick+=delegate{ShowWorkspace();};
            api.ExitRequested=delegate{if(IsHandleCreated)BeginInvoke((Action)delegate{exiting=true;Close();});};
            api.ShowRequested=delegate{if(IsHandleCreated)BeginInvoke((Action)ShowWorkspace);};
            api.HandsActivityChanged=delegate{if(!IsHandleCreated||IsDisposed||Disposing)return;if(InvokeRequired)Invoke((Action)UpdateHandsVisuals);else UpdateHandsVisuals();};
            handsVisualTimer.Interval=100;handsVisualTimer.Tick+=delegate{UpdateHandsVisuals();};handsVisualTimer.Start();
            FormClosed+=delegate{api.ExitRequested=null;api.HandsActivityChanged=null;api.BrowserShowRequested=null;api.BrowserEmbedded=null;api.BrowserStandaloneChosen=null;handsVisualTimer.Stop();handsVisualTimer.Dispose();escapeCancel.Dispose();systemCursor.Dispose();handsOverlays.Dispose();};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(!exiting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;HideToTray();}};
            AutoScaleMode=AutoScaleMode.None;Font=new Font("Segoe UI",9.5f);BackColor=Palette.Back;ForeColor=Palette.Text;Size=new Size(1300,1000);MinimumSize=new Size(1080,940);
            var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=2,RowCount=1};root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,232));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));var bodyHost=new Panel{Dock=DockStyle.Fill,BackColor=Palette.Back};var handsPanel=new HandsTimelinePanel(api){Visible=false};bodyHost.Controls.Add(root);bodyHost.Controls.Add(handsPanel);var browserPanel=new BrowserPanel{Visible=false};bodyHost.Controls.Add(browserPanel);var navigation=new FlowLayoutPanel{Dock=DockStyle.Top,Height=56,Padding=new Padding(20,10,0,0),BackColor=Palette.Panel,WrapContents=false,AccessibleRole=AccessibleRole.PageTabList};var visionTabButton=new ActionButton{Text="Vision",Selected=true,Width=126,AccessibleRole=AccessibleRole.PageTab};var handsTabButton=new ActionButton{Text="Hands",Width=126,AccessibleRole=AccessibleRole.PageTab};visionTabButton.Click+=delegate{browserPanel.Hide();handsPanel.Hide();root.Show();root.BringToFront();visionTabButton.Selected=true;handsTabButton.Selected=false;visionTabButton.Invalidate();handsTabButton.Invalidate();};handsTabButton.Click+=delegate{browserPanel.Hide();root.Hide();handsPanel.Show();handsPanel.BringToFront();visionTabButton.Selected=false;handsTabButton.Selected=true;visionTabButton.Invalidate();handsTabButton.Invalidate();};var browserTabButton=new ActionButton{Text="Browser",Width=126,AccessibleRole=AccessibleRole.PageTab};browserTabButton.Click+=delegate{root.Hide();handsPanel.Hide();browserPanel.Show();browserPanel.BringToFront();visionTabButton.Selected=false;handsTabButton.Selected=false;browserTabButton.Selected=true;navigation.Invalidate(true);};api.BrowserEmbedded=()=>browserPanel.IsEmbedded;api.BrowserStandaloneChosen=()=>browserPanel.StandaloneChosen;api.BrowserShowRequested=delegate{if(!IsDisposed&&IsHandleCreated)Invoke((Action)delegate{ShowWorkspace();browserPanel.RequestStart();browserTabButton.PerformClick();});};visionTabButton.Click+=delegate{browserTabButton.Selected=false;browserTabButton.Invalidate();};handsTabButton.Click+=delegate{browserTabButton.Selected=false;browserTabButton.Invalidate();};navigation.Controls.Add(visionTabButton);navigation.Controls.Add(handsTabButton);navigation.Controls.Add(browserTabButton);
            var settingsPanel=new SettingsPanel(api,SaveSettings,()=>browserPanel.ManageFiles()){Visible=false};bodyHost.Controls.Add(settingsPanel);var settingsButton=new ActionButton{Text="Settings",Width=126,AccessibleRole=AccessibleRole.PageTab};navigation.Controls.Add(settingsButton);
            settingsButton.Click+=delegate{root.Hide();handsPanel.Hide();browserPanel.Hide();settingsPanel.Show();settingsPanel.BringToFront();visionTabButton.Selected=handsTabButton.Selected=browserTabButton.Selected=false;settingsButton.Selected=true;navigation.Invalidate(true);};
            foreach(var tabButton in new[]{visionTabButton,handsTabButton,browserTabButton})tabButton.Click+=delegate{settingsPanel.Hide();settingsButton.Selected=false;settingsButton.Invalidate();};
            var automationsPanel=new AutomationsPanel(api){Visible=false};bodyHost.Controls.Add(automationsPanel);var automationsButton=new ActionButton{Text="Automations",Width=140,AccessibleRole=AccessibleRole.PageTab};navigation.Controls.Add(automationsButton);
            automationsButton.Click+=delegate{root.Hide();handsPanel.Hide();browserPanel.Hide();settingsPanel.Hide();automationsPanel.Show();automationsPanel.BringToFront();visionTabButton.Selected=handsTabButton.Selected=browserTabButton.Selected=settingsButton.Selected=false;automationsButton.Selected=true;navigation.Invalidate(true);};
            foreach(var other in new[]{visionTabButton,handsTabButton,browserTabButton,settingsButton})other.Click+=delegate{automationsPanel.Hide();automationsButton.Selected=false;automationsButton.Invalidate();};
            var activityPanel=new ActivityTimelinePanel(api){Visible=false};bodyHost.Controls.Add(activityPanel);var activityButton=new ActionButton{Text="Activity",Width=120,AccessibleRole=AccessibleRole.PageTab};navigation.Controls.Add(activityButton);activityButton.Click+=delegate{root.Hide();handsPanel.Hide();browserPanel.Hide();settingsPanel.Hide();automationsPanel.Hide();activityPanel.Show();activityPanel.BringToFront();visionTabButton.Selected=handsTabButton.Selected=browserTabButton.Selected=settingsButton.Selected=automationsButton.Selected=false;activityButton.Selected=true;navigation.Invalidate(true);};foreach(var button in new[]{visionTabButton,handsTabButton,browserTabButton,settingsButton,automationsButton})button.Click+=delegate{activityPanel.Hide();activityButton.Selected=false;activityButton.Invalidate();};

            canvas.PointSelected+=delegate(Point p){var frame=presentedFrame;if(frame==null)return;automationsPanel.InsertTarget(frame.Bounds.X+p.X,frame.Bounds.Y+p.Y,frame.Id);frameInfo.Text="Picked desktop "+(frame.Bounds.X+p.X)+", "+(frame.Bounds.Y+p.Y)+" · added to Automations draft";};
            handsPanel.InspectFrame=delegate(string id){var frame=api.FindFrame(id);if(frame==null){MessageBox.Show(this,"This exact frame is no longer available.","Historical frame unavailable");return;}selected=frame;live=false;mode="view";crop=Rectangle.Empty;visionTabButton.PerformClick();Render();};
            var header = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Palette.Panel };
            var releaseSlot = new Panel { Dock = DockStyle.Right, Width = 126, Padding = new Padding(0, 10, 20, 10) };
            var releaseButton = new ActionButton {
                Dock = DockStyle.Fill, Text = "v" + ReleaseNotes.Version,
                AccessibleName = "Version " + ReleaseNotes.Version + ", open changelog"
            };
            releaseButton.Click += delegate { ShowChangelog(); };
            releaseSlot.Controls.Add(releaseButton);
            navigation.Dock = DockStyle.Fill;
            header.Controls.Add(navigation);
            header.Controls.Add(releaseSlot);
            Controls.Add(bodyHost);
            Controls.Add(header);
            var sidebar=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(0,0,18,0)};
            foreach(int h in new[]{100,280,150,154})sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute,h));sidebar.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.Controls.Add(sidebar,0,0);
            var brand=new Panel{Dock=DockStyle.Fill};brand.Controls.Add(Label("DOTS  /  VISION",10,FontStyle.Bold,Palette.Accent,2,8));brand.Controls.Add(Label("Dots Body",23,FontStyle.Bold,Palette.Text,0,29));brand.Controls.Add(Label("Your local capture workspace",9,FontStyle.Regular,Palette.Muted,2,75));sidebar.Controls.Add(brand,0,0);
            var captureCard=SideCard(sidebar,1,"CAPTURE SOURCE");SetupCombo(displays,16,44,178);displays.AccessibleName="Capture display";captureCard.Controls.Add(displays);
            captureCard.Controls.Add(Label("HISTORY WINDOW · 256 MB CAP",8,FontStyle.Bold,Palette.Muted,16,86));
            SetupCombo(retention,16,110,178);retention.AccessibleName="History retention";retention.Items.AddRange(new object[]{"10 seconds","1 minute","5 minutes"});retention.SelectedIndex=Array.IndexOf(new[]{10,60,300},engine.RetentionSeconds);retention.SelectedIndexChanged+=delegate{engine.SetRetention(new[]{10,60,300}[retention.SelectedIndex]);lastId=null;RefreshFrames();};captureCard.Controls.Add(retention);
            state.Location=new Point(16,154);state.Size=new Size(180,44);captureCard.Controls.Add(state);
            capture.Text="Start capture";capture.Accent=true;capture.Location=new Point(16,212);capture.Size=new Size(178,39);capture.Click+=delegate{if(engine.Running)engine.Pause();else engine.Start();api.PersistCaptureState();UpdateStatus();Render();};captureCard.Controls.Add(capture);
            var budgetCard=SideCard(sidebar,2,"IMAGE BUDGET");SetupCombo(budget,16,44,178);budget.Items.AddRange(new object[]{"Economy  ·  1280 px","Balanced  ·  1600 px","Detail  ·  1920 px"});budget.SelectedIndex=1;budgetCard.Controls.Add(budget);budgetCard.Controls.Add(Label("Smaller overview. Detail on demand.",8,FontStyle.Regular,Palette.Muted,16,89));budget.SelectedIndexChanged+=delegate{api.OutputEdge=new[]{1280,1600,1920}[budget.SelectedIndex];Render();UpdateStatus();};
            var agentCard=SideCard(sidebar,3,"AGENT CONNECTION");agent.Text="Allow agent access";agent.Checked=api.Enabled;agent.AutoSize=true;agent.Location=new Point(16,47);agent.CheckedChanged+=delegate{api.Enabled=agent.Checked;UpdateStatus();};agentCard.Controls.Add(agent);connection.Location=new Point(16,84);connection.Size=new Size(180,44);connection.ForeColor=Palette.Muted;agentCard.Controls.Add(connection);
            var foot=new Panel{Dock=DockStyle.Fill};var startup=new CheckBox{Text="Capture at Windows sign-in",AutoSize=true,Location=new Point(0,12),Checked=AppSettings.StartupEnabled};startup.CheckedChanged+=delegate{try{AppSettings.StartupEnabled=startup.Checked;}catch(Exception error){MessageBox.Show(this,error.Message,"Startup setting");}};foot.Controls.Add(startup);foot.Controls.Add(Label("VIEW   /   HISTORY   /   ZOOM",8,FontStyle.Bold,Palette.Muted,0,43));foot.Controls.Add(Label("Local vision + input · Close to tray",8,FontStyle.Regular,Palette.Muted,0,70));sidebar.Controls.Add(foot,0,4);
            sidebar.Visible=false;root.ColumnStyles[0].Width=0;
            var workspace=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7};foreach(int h in new[]{56,80,84})workspace.RowStyles.Add(new RowStyle(SizeType.Absolute,h));workspace.RowStyles.Add(new RowStyle(SizeType.Percent,100));foreach(int h in new[]{85,30,132})workspace.RowStyles.Add(new RowStyle(SizeType.Absolute,h));root.Controls.Add(workspace,1,0);
            var heading=new Panel{Dock=DockStyle.Fill};heading.Controls.Add(WorkspaceStyle.Heading("Capture workspace"));workspace.Controls.Add(heading,0,0);
            var metrics=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=new Padding(0,0,0,10)};for(int i=0;i<4;i++)metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));AddMetric(metrics,0,"ROLLING BUFFER",bufferValue);AddMetric(metrics,1,"CAPTURE INTERVAL",cadenceValue);AddMetric(metrics,2,"OUTPUT LIMIT",budgetValue);AddMetric(metrics,3,"AGENT ACCESS",accessValue);workspace.Controls.Add(metrics,0,1);
            var tools=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,Margin=new Padding(0)};tools.Controls.Add(capture);ModeButton(viewButton,"View","view");ModeButton(historyButton,"History","history");ModeButton(zoomButton,"Zoom","zoom");tools.Controls.AddRange(new Control[]{viewButton,historyButton,zoomButton});tools.Controls.Add(Button("Follow live",delegate{live=true;mode="view";selected=engine.Snapshot().LastOrDefault();crop=Rectangle.Empty;Render();}));tools.Controls.Add(Button("Minimize",delegate{WindowState=FormWindowState.Minimized;}));tools.Controls.Add(Button("Keep frame",delegate{if(selected==null){MessageBox.Show(this,"Select a captured frame first.","Save moment");return;}if(api.Library==null){MessageBox.Show(this,api.LibraryError,"Library unavailable");return;}LibraryForm.SaveMoment(this,api.Library,presentedFrame??selected);}));tools.Controls.Add(Button("Library",delegate{if(api.Library==null){MessageBox.Show(this,api.LibraryError,"Library unavailable");return;}using(var library=new LibraryForm(api.Library))library.ShowDialog(this);}));tools.Controls.Add(Button("Read text",async delegate{if(presentedFrame==null)return;var exact=presentedFrame;try{LibraryForm.ShowText(this,CaptureApi.Json().Serialize(await LocalOcr.Read(exact,mode=="zoom"&&!crop.IsEmpty?crop:ImageRenderer.Full(exact),null,200)));}catch(Exception e){MessageBox.Show(this,e.GetBaseException().Message,"OCR unavailable");}}));workspace.Controls.Add(tools,0,2);
            canvas.Dock=DockStyle.Fill;canvas.Margin=new Padding(0);canvas.ZoomStarted+=delegate{PinVisibleFrame();};canvas.RegionSelected+=delegate(Rectangle region){crop=region;mode="zoom";live=false;Render();};workspace.Controls.Add(canvas,0,3);
            var information=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=new Padding(0),Padding=new Padding(4,8,0,0)};foreach(int h in new[]{26,22,22})information.RowStyles.Add(new RowStyle(SizeType.Absolute,h));foreach(var label in new[]{timestamp,utc,frameInfo}){label.Dock=DockStyle.Fill;label.TextAlign=ContentAlignment.MiddleLeft;label.AutoEllipsis=true;}timestamp.Font=new Font("Segoe UI",11,FontStyle.Bold);timestamp.ForeColor=Palette.Text;utc.ForeColor=Palette.Muted;frameInfo.ForeColor=Palette.Muted;information.Controls.Add(timestamp,0,0);information.Controls.Add(utc,0,1);information.Controls.Add(frameInfo,0,2);workspace.Controls.Add(information,0,4);
            var hint=new Label{Text="Recent frames    ·    Select a frame to pin it. Drag in the preview to zoom.",ForeColor=Palette.Muted,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};workspace.Controls.Add(hint,0,5);
            history.Dock=DockStyle.Fill;history.BackColor=Palette.Panel;history.ForeColor=Palette.Text;history.BorderStyle=BorderStyle.None;history.View=View.LargeIcon;history.MultiSelect=false;history.HideSelection=false;history.AccessibleName="Recent captured frames";history.ListViewItemSorter=new NewestFirst();thumbs.ImageSize=new Size(160,90);thumbs.ColorDepth=ColorDepth.Depth24Bit;history.LargeImageList=thumbs;history.ShowItemToolTips=true;
            history.ItemSelectionChanged+=delegate(object sender,ListViewItemSelectionChangedEventArgs e){if(e.IsSelected&&!updatingHistorySelection){selected=(Frame)e.Item.Tag;live=false;mode="view";crop=Rectangle.Empty;Render();}};workspace.Controls.Add(history,0,6);
            displays.SelectedIndexChanged+=delegate{if(displays.SelectedIndex<0)return;engine.SelectDisplay(screens[displays.SelectedIndex]);api.ClearReferences();selected=null;crop=Rectangle.Empty;lastId=null;live=true;mode="view";RefreshFrames();}; SelectCaptureDisplay(Screen.AllScreens.Any(s=>s.DeviceName==api.Preferences.SelectedDisplay)?api.Preferences.SelectedDisplay:Screen.PrimaryScreen.DeviceName); api.SelectDisplayRequested=delegate(string id){if(!IsHandleCreated)throw new InvalidOperationException("The capture UI is still starting. Retry shortly.");Invoke((Action)(()=>SelectCaptureDisplay(id)));};
            retention.SelectedIndexChanged+=delegate{SaveSettings();};budget.SelectedIndex=Array.IndexOf(new[]{1280,1600,1920},api.OutputEdge);budget.SelectedIndexChanged+=delegate{SaveSettings();};agent.CheckedChanged+=delegate{SaveSettings();};
            refresh.Interval=500;refresh.Tick+=delegate{RefreshFrames();};refresh.Start();FormClosed+=delegate{tray.Visible=false;tray.Dispose();menu.Dispose();refresh.Stop();refresh.Dispose();api.Dispose();engine.Dispose();thumbs.Dispose();};Render();UpdateStatus();
            NativeWorkspaceTheme.Apply(this);
            using(var graphics=CreateGraphics()){float scale=graphics.DpiX/96f;if(scale!=1f){Scale(new SizeF(scale,scale));DialogLayout.ScaleColumns(this,scale);}int w=Math.Min(256,(int)(160*scale));thumbs.ImageSize=new Size(w,w*9/16);}
            var work=Screen.FromControl(this).WorkingArea;Size=new Size(Math.Min(Width,work.Width-80),Math.Min(Height,work.Height-80));StartPosition=FormStartPosition.Manual;Location=new Point(work.Left+(work.Width-Width)/2,work.Top+(work.Height-Height)/2);
        }
        void SelectCaptureDisplay(string id){var available=Screen.AllScreens;if(!available.Any(s=>s.DeviceName==id))throw new ArgumentException("Display disconnected. Query screens again.");screens=available;displays.BeginUpdate();try{displays.Items.Clear();foreach(var screen in screens)displays.Items.Add(screen.DeviceName.Replace(@"\\.\","")+" · "+screen.Bounds.Width+" × "+screen.Bounds.Height);displays.SelectedIndex=Array.FindIndex(screens,s=>s.DeviceName==id);}finally{displays.EndUpdate();}}
        void ShowChangelog() {
            float scale;
            using (var graphics = CreateGraphics()) scale = graphics.DpiX / 96f;
            Func<int,int> px = value => (int)Math.Round(value * scale);
            Rectangle work = Screen.FromControl(this).WorkingArea;
            int width = Math.Min(px(880), (int)(work.Width * 0.92));
            int height = Math.Min(px(590), (int)(work.Height * 0.86));
            using (var dialog = new Form {
                Text = "Dots Body changelog", StartPosition = FormStartPosition.CenterParent,
                AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(width, height),
                MinimumSize = new Size(Math.Min(px(540), width), Math.Min(px(360), height)), Padding = new Padding(px(16)),
                Font = Font, BackColor = Palette.Back, ForeColor = Palette.Text,
                ShowInTaskbar = false, ShowIcon = false, MinimizeBox = false
            })
            using (var releaseFont = new Font(Font.FontFamily, 12, FontStyle.Bold)) {
                var notes = new RichTextBox {
                    Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false, AccessibleName = "Release notes",
                    Font = Font, BorderStyle = BorderStyle.None, BackColor = Palette.Raised, ForeColor = Palette.Text,
                    WordWrap = true, ScrollBars = RichTextBoxScrollBars.Vertical
                };
                foreach (var rawLine in ReleaseNotes.Read().Split('\n').Skip(1).SkipWhile(String.IsNullOrWhiteSpace)) {
                    string line = rawLine.TrimEnd('\r').Replace("`", "");
                    bool heading = line.StartsWith("## ", StringComparison.Ordinal);
                    if (heading) line = line.Substring(3);
                    else if (line.StartsWith("- ", StringComparison.Ordinal)) line = "• " + line.Substring(2);
                    int offset = notes.TextLength;
                    notes.AppendText(line + Environment.NewLine);
                    if (heading) {
                        notes.Select(offset, line.Length);
                        notes.SelectionFont = releaseFont;
                        notes.SelectionColor = Palette.Accent;
                    }
                }
                notes.Select(0, 0);
                var paper = new Panel { Dock = DockStyle.Fill, Padding = new Padding(px(12)), BackColor = Palette.Raised };
                paper.Controls.Add(notes);
                var title = WorkspaceStyle.Heading("Changelog");
                title.Height = Math.Max(px(48), TextRenderer.MeasureText(title.Text, title.Font).Height + px(12));
                title.Padding = new Padding(px(12), 0, 0, 0);
                var footer = new Panel { Dock = DockStyle.Bottom, Height = px(48), Padding = new Padding(0, px(12), 0, 0) };
                var close = new ActionButton { Dock = DockStyle.Right, Width = px(104), Text = "Close", DialogResult = DialogResult.Cancel };
                footer.Controls.Add(close);
                dialog.Controls.Add(paper);
                dialog.Controls.Add(title);
                dialog.Controls.Add(footer);
                dialog.CancelButton = close;
                dialog.ActiveControl = close;
                NativeWorkspaceTheme.Apply(dialog);
                dialog.ShowDialog(this);
            }
        }
        void SaveSettings(){try{api.SaveRuntimeSettings();}catch(Exception error){connection.Text="Settings could not be saved: "+error.Message;}}
        public void HideToTray(){Hide();ShowInTaskbar=false;}
        public void ShowWorkspace(){ShowInTaskbar=true;Show();WindowState=FormWindowState.Normal;Activate();}
        static Label Label(string text,float size,FontStyle style,Color color,int x,int y){return new Label{Text=text,BackColor=Color.Transparent,Font=new Font("Segoe UI",size,style),ForeColor=color,AutoSize=true,Location=new Point(x,y)};}
        static void SetupCombo(ComboBox combo,int x,int y,int width){combo.DropDownStyle=ComboBoxStyle.DropDownList;combo.FlatStyle=FlatStyle.Flat;combo.BackColor=Palette.Raised;combo.ForeColor=Palette.Text;combo.Location=new Point(x,y);combo.Width=width;}
        Card SideCard(TableLayoutPanel parent,int row,string title){var card=new Card{Dock=DockStyle.Fill,Margin=new Padding(0,0,0,12)};card.Controls.Add(Label(title,9,FontStyle.Bold,Palette.Muted,16,16));parent.Controls.Add(card,0,row);return card;}
        ActionButton Button(string text,EventHandler action){var button=new ActionButton{Text=text,Width=104};button.Click+=action;return button;}
        void PinVisibleFrame(){
            live=false;if(presentedFrame==null)return;selected=presentedFrame;
            updatingHistorySelection=true;try{foreach(ListViewItem item in history.Items)item.Selected=((Frame)item.Tag).Id==selected.Id;}finally{updatingHistorySelection=false;}
        }
        void ModeButton(ActionButton button,string text,string target){button.Text=text;button.Width=84;button.Click+=delegate{mode=target;if(target=="zoom"){PinVisibleFrame();if(selected!=null&&crop.IsEmpty)crop=ImageRenderer.NormalizedCrop(selected,.25,.25,.5,.5);}Render();};}
        void AddMetric(TableLayoutPanel parent,int column,string title,Label value){var card=new Card{Dock=DockStyle.Fill,Margin=new Padding(0,0,column==3?0:10,0),Padding=new Padding(12)};card.Controls.Add(Label(title,8,FontStyle.Bold,Palette.Muted,12,10));value.BackColor=Color.Transparent;value.Location=new Point(12,31);value.Size=new Size(170,28);value.Font=new Font("Segoe UI",15,FontStyle.Bold);card.Controls.Add(value);parent.Controls.Add(card,column,0);}
        void UpdateStatus(){trayCapture.Text=engine.Running?"Pause capture":"Start capture";tray.Text=engine.Running?"Dots Body · Capturing":"Dots Body · Paused";capture.Text=engine.Running?"Pause capture":"Start capture";capture.Invalidate();state.Text=engine.Error!=null?"Capture needs attention\n"+engine.Error:engine.Running?"●  CAPTURING\n"+(live?"Following latest frame":"Inspecting a pinned frame"):"○  PAUSED\nReady when you are";state.ForeColor=engine.Error!=null?Color.Salmon:engine.Running?Palette.Accent:Palette.Muted;connection.Text=api.Error!=null?"Connection needs attention":api.Enabled?"MCP available\n"+api.RequestCount+" image/status requests":"Agent access is off";accessValue.Text=api.Enabled?"Available":"Disabled";accessValue.ForeColor=api.Enabled?Palette.Accent:Palette.Muted;budgetValue.Text=api.OutputEdge.ToString("N0")+" px";cadenceValue.Text=engine.IntervalMs+" ms";foreach(var b in new[]{viewButton,historyButton,zoomButton}){b.Selected=(b==viewButton&&mode=="view")||(b==historyButton&&mode=="history")||(b==zoomButton&&mode=="zoom");b.Invalidate();}}
        async void RefreshFrames(){
            api.ApplyCapturePolicy();UpdateStatus();if(!Visible||WindowState==FormWindowState.Minimized||!canvas.Visible)return;
            var frames=engine.Snapshot();bufferValue.Text=frames.Length+" / "+engine.Capacity;
            var id=frames.Length==0?"empty":frames[frames.Length-1].Id;
            if(lastId!=id){lastId=id;if(live&&frames.Length>0){selected=frames[frames.Length-1];crop=Rectangle.Empty;}Render();}else UpdateTime();
            if(thumbnailsBusy)return;
            var wanted=frames.Skip(Math.Max(0,frames.Length-24)).ToArray();
            var missing=wanted.Where(f=>!history.Items.ContainsKey(f.Id)).ToArray();
            if(missing.Length==0&&history.Items.Count==wanted.Length)return;
            thumbnailsBusy=true;var thumbnails=new List<KeyValuePair<Frame,Bitmap>>();
            try{
                await Task.Run(delegate{
                    try{foreach(var frame in missing){
                        var thumbnail=new Bitmap(256,144);
                        try{using(var source=frame.Decode())using(var g=Graphics.FromImage(thumbnail)){
                            g.Clear(Palette.Back);double scale=Math.Min(256.0/source.Width,144.0/source.Height);int w=(int)(source.Width*scale),h=(int)(source.Height*scale);g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(source,(256-w)/2,(144-h)/2,w,h);
                        }thumbnails.Add(new KeyValuePair<Frame,Bitmap>(frame,thumbnail));}catch{thumbnail.Dispose();throw;}
                    }}catch{foreach(var row in thumbnails)row.Value.Dispose();thumbnails.Clear();throw;}
                });
                if(IsDisposed||Disposing)return;
                var retained=engine.Snapshot();var keep=new HashSet<string>(retained.Skip(Math.Max(0,retained.Length-24)).Select(f=>f.Id));
                history.BeginUpdate();try{
                    foreach(ListViewItem item in history.Items.Cast<ListViewItem>().ToArray())if(!keep.Contains(item.Name)){history.Items.Remove(item);thumbs.Images.RemoveByKey(item.Name);}
                    foreach(var row in thumbnails){var frame=row.Key;if(!keep.Contains(frame.Id)||history.Items.ContainsKey(frame.Id))continue;thumbs.Images.Add(frame.Id,row.Value);history.Items.Add(new ListViewItem(frame.CapturedUtc.ToLocalTime().ToString("HH:mm:ss.fff"),frame.Id){Name=frame.Id,Tag=frame,ToolTipText=frame.LocalTime});}
                    history.Sort();
                }finally{history.EndUpdate();}
            }catch(Exception error){if(!IsDisposed&&!Disposing)frameInfo.Text="Thumbnail error: "+error.Message;}
            finally{foreach(var row in thumbnails)row.Value.Dispose();thumbnailsBusy=false;}
        }
        async void Render(){
            renderPending=true;if(rendering)return;rendering=true;
            try{while(renderPending&&!IsDisposed&&!Disposing){
                renderPending=false;UpdateStatus();
                if(selected==null){canvas.Present(null,false);presentedFrame=null;UpdateTime();continue;}
                if(!Visible||WindowState==FormWindowState.Minimized||!canvas.Visible)continue;
                var exact=selected;var requestedMode=mode;var requestedCrop=crop;var requestedLive=live;int edge=api.OutputEdge;bool running=engine.Running;string error=engine.Error;
                var sequence=requestedMode=="history"?engine.Snapshot():null;
                using(var result=await Task.Run(()=>requestedMode=="history"?(sequence.Length==0?null:ImageRenderer.History(sequence,6,Math.Min(1536,edge),running,error)):ImageRenderer.View(exact,requestedMode=="zoom"&&!requestedCrop.IsEmpty?requestedCrop:ImageRenderer.Full(exact),edge,running,error))){
                    if(IsDisposed||Disposing)return;
                    bool sameFrame=selected==exact||(requestedLive&&live&&selected!=null&&selected.Display==exact.Display);
                    if(sameFrame&&mode==requestedMode&&crop==requestedCrop&&api.OutputEdge==edge&&canvas.Visible){canvas.Present(result,requestedMode!="history");presentedFrame=result==null?null:exact;presentedMode=requestedMode;UpdateTime();}
                }
            }}catch(Exception error){if(!IsDisposed&&!Disposing)frameInfo.Text="Preview error: "+error.Message;}
            finally{rendering=false;}
        }
        void UpdateTime(){var shown=presentedFrame;if(shown==null){timestamp.Text="No captured frame yet";utc.Text="Every image carries its full capture date, time, and UTC offset.";frameInfo.Text="Originals stay local. Agent images use the selected output limit.";return;}
            if(presentedMode=="history"){timestamp.Text="History · each panel has its own capture date and time";utc.Text="Read left to right, top to bottom: oldest to newest.";frameInfo.Text="Use a panel's exact frame ID to inspect that moment. History is an overview, not a live video.";return;}
            timestamp.Text="Captured  "+shown.LocalTime;utc.Text="UTC  "+shown.CapturedUtc.ToString("yyyy-MM-dd HH:mm:ss.fff'Z'")+"   ·   "+shown.TimeZoneId;double age=(DateTime.UtcNow-shown.CapturedUtc).TotalSeconds;frameInfo.Text=(!live?"PINNED · "+shown.Id.Substring(0,8):engine.Running?"LATEST":"PAUSED")+"   ·   "+shown.Display+"   ·   "+age.ToString("F1")+"s since capture   ·   "+shown.Bounds.Width+" × "+shown.Bounds.Height+" original pixels";}
        void SaveImage(){var exact=presentedFrame;var kind=presentedMode;if(exact==null)return;using(var snapshot=canvas.SnapshotImage())using(var dialog=new SaveFileDialog{Filter="Labelled PNG image|*.png",FileName="dots-screen-"+kind+"-"+exact.CapturedUtc.ToString("yyyyMMdd-HHmmss-fff'Z'")+".png"}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;try{snapshot.Save(dialog.FileName,System.Drawing.Imaging.ImageFormat.Png);}catch(Exception error){MessageBox.Show(this,error.Message,"Could not save image");}}}
        sealed class NewestFirst:System.Collections.IComparer{public int Compare(object left,object right){return ((Frame)((ListViewItem)right).Tag).CapturedUtc.CompareTo(((Frame)((ListViewItem)left).Tag).CapturedUtc);}}
    }
}
