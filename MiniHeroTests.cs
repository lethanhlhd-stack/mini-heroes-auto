using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class MiniHeroTests
{
    private const string Device = "emulator-5554";

    [STAThread]
    private static void Main()
    {
        Check(EquipmentAutomation.ParseHeroLevel("lvioo") == 100 && EquipmentAutomation.ParseHeroLevel("lvi00") == 100, "Hero OCR accepts Lv100 with i and o substitutions");
        Check(EquipmentAutomation.ParseHeroLevel("lv95") == 95 && EquipmentAutomation.ParseHeroLevel("lv135") == 135 && EquipmentAutomation.ParseHeroLevel("100") == -1, "Only a labeled hero level is accepted");
        Check(EquipmentAutomation.RemainingHeroTaps(95,135) == 40 && EquipmentAutomation.RemainingHeroTaps(100,135) == 35 && EquipmentAutomation.RemainingHeroTaps(133,135) == 2 && EquipmentAutomation.RemainingHeroTaps(135,135) == 0, "Hero taps reflect only the remaining levels");
        Check(EquipmentAutomation.NeedsHeroQuick90(62, 135) && EquipmentAutomation.NeedsHeroQuick90(89, 90) && !EquipmentAutomation.NeedsHeroQuick90(90, 135) && !EquipmentAutomation.NeedsHeroQuick90(95, 135) && !EquipmentAutomation.NeedsHeroQuick90(62, 80), "Quick Lv90 is required only for eligible heroes and targets");
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string logPath = Path.Combine(root, "inputs.txt");
        File.Delete(logPath);
        string screenPath = Path.Combine(root, "screen.png");
        var adb = new Adb(Path.Combine(root, "FakeAdb.exe"));
        Check(adb.Devices(CancellationToken.None).SequenceEqual(new[] { Device }), "Local device discovery");
        var tap = new MissionStep { Name = "Nhiệm vụ", Action = "tap", Width = 100, Height = 200, X = 20, Y = 40, AnchorX = 20, AnchorY = 40 };
        using (var image = new Bitmap(100, 200))
        {
            using (Graphics g = Graphics.FromImage(image)) g.Clear(Color.CornflowerBlue);
            image.Save(screenPath, ImageFormat.Png);
            tap.Sample = Convert.ToBase64String(new byte[147]);
        }
        var swipe = new MissionStep { Name = "Vuốt cũ", Action = "swipe", Width = 100, Height = 200, X = 30, Y = 120 };
        var wait = new MissionStep { Name = "Chờ", Action = "wait", Delay = 10 };
        var data = new Mission { Version = 1, Repeats = 2, Timeout = 1, Steps = new List<MissionStep> { wait, tap, swipe } };
        data = MissionRunner.Load(MissionRunner.Json.Serialize(data));
        Check(data.Steps[1].Name == "Nhiệm vụ" && data.Steps[2].Action == "double-click" && data.Steps[2].Y == 120,
            "Legacy profile opens and converts a swipe to a double click at its start point");
        MissionRunner.CheckStep(adb, Device, data.Steps[1], Console.WriteLine, CancellationToken.None);
        Check(!File.Exists(logPath), "Checking a click step sends no input");
        MissionRunner.Run(adb, Device, data, Console.WriteLine, CancellationToken.None);
        string[] inputs = File.ReadAllLines(logPath);
        string click = "-s " + Device + " shell input mouse tap 20 40";
        string doubleClick = "-s " + Device + " shell input mouse tap 30 120 && input mouse tap 30 120";
        Check(inputs.SequenceEqual(new[] { click, doubleClick, click, doubleClick }),
            "Fixed clicks run in order and ignore a mismatched legacy screenshot sample");
        File.Delete(logPath);
        data.Steps[1].Width++;
        Expect<InvalidOperationException>(() => MissionRunner.Run(adb, Device, data, s => { }, CancellationToken.None));
        Check(!File.Exists(logPath), "Resolution mismatch blocks input");
        data.Steps[1].Width--;
        string hang = Path.Combine(root, "hang.txt");
        File.WriteAllText(hang, "");
        try
        {
            using (var stop = new CancellationTokenSource(250))
            {
                var elapsed = Stopwatch.StartNew();
                Expect<OperationCanceledException>(() => MissionRunner.Run(adb, Device, data, s => { }, stop.Token));
                Check(elapsed.ElapsedMilliseconds < 2000, "Stop interrupts stalled ADB capture");
            }
        }
        finally { File.Delete(hang); }
        VerifyRightClickAndKey(adb, logPath);
        VerifyMouseWheel(adb, logPath);
        VerifyDragDirections(adb, logPath);
        VerifyBeachRecognition();
        VerifyBeachRoutePriority();
        VerifyArenaRotation();
        VerifyMovingTemplate(adb, screenPath, logPath);
        VerifyCombinedRecognition(adb, screenPath, logPath);
        VerifyImageAccuracy();
        VerifyAnimatedImage();
        VerifyLoopModes(adb);
        VerifyStepRepeats(adb, logPath);
        VerifyImageStopsRepeat(adb, screenPath, logPath);
        VerifyRandomClick(adb, logPath);
        Application.EnableVisualStyles();
        Exception uiError = null;
        using (var dispatcher = new Control())
        {
            dispatcher.CreateControl();
            dispatcher.BeginInvoke((Action)(() => {
                try { VerifyWindowTests(adb, root); }
                catch (Exception error) { uiError = error; }
                finally { Application.ExitThread(); }
            }));
            Application.Run();
        }
        if (uiError != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(uiError).Throw();
        Console.WriteLine("PASS");
    }

    private static void VerifyWindowTests(Adb adb, string root)
    {
        // Window startup now discovers devices. Keep UI tests on the isolated replay device.
        File.WriteAllText(Path.Combine(root, "MiniHero.settings.json"), MissionRunner.Json.Serialize(new {
            AdbPath = Path.Combine(root, "FakeAdb.exe"), Device = Device
        }));
        using (var form = new MainWindow()) { form.Show(); VerifyEditorToggle(form); }
        using (var form = new MainWindow()) { form.Show(); VerifyLongListPainting(form); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyAutoStepNames(form); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyStepEditing(form); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyDragEditor(form); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyPhysicalKeyEditor(form); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifySelectedCheck(form, root); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyLinkedJson(form, adb, root); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyMenus(form); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyStepClipboard(form); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyBulkWaitTimes(form); }
        using (var form = new MainWindow()) { ShowEditor(form); VerifyStepShortcuts(form, root); }
        using (var form = new MainWindow())
        {
            ShowEditor(form);
            Application.DoEvents();
            VerifyImageNameEditor(form);
            VerifyLoopEditor(form);
            form.PerformLayout();
            using (var snapshot = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(snapshot, new Rectangle(0, 0, form.Width, form.Height));
                snapshot.Save(Path.Combine(root, "ui.png"), ImageFormat.Png);
            }
        }
        VerifyAppPreferences(root);
        VerifyBlankStartup(root);
        VerifyImportedAiSchedule(root);
        VerifyPlaybackControls(root);
        VerifyEnglishPreference(root);
    }

    private static void VerifyPlaybackControls(string root)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        string inputs = Path.Combine(root, "inputs.txt");
        File.Delete(inputs);
        try
        {
            using (var form = new MainWindow())
            {
                form.Show();
                var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
                var grid = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
                var devices = (ComboBox)window.GetField("devices", fields).GetValue(form);
                ((TextBox)window.GetField("adbPath", fields).GetValue(form)).Text = Path.Combine(root, "FakeAdb.exe");
                ((NumericUpDown)window.GetField("repeats", fields).GetValue(form)).Value = 1;
                devices.Items.Add(Device);
                devices.SelectedIndex = 0;
                var play = (Button)window.GetField("playButton", fields).GetValue(form);
                var stop = (Button)window.GetField("stop", fields).GetValue(form);
                var log = (RichTextBox)window.GetField("log", fields).GetValue(form);
                items.Add(new MissionStep { Name = "Chờ thử", Action = "wait", Delay = 650 });
                items.Add(new MissionStep { Name = "Gửi tiếp", Action = "key", KeyCode = 66 });
                window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
                play.PerformClick();
                WaitForUi(() => grid.RunningIndex == 0, 3000);
                Check(play.Text == "Tạm dừng" && stop.Text == "Kết thúc (Esc)" && grid.RunningIndex == 0,
                    "Play switches to pause while Stop remains available");
                play.PerformClick();
                WaitForUi(() => File.Exists(inputs), 850);
                Check(play.Text == "Chạy tiếp" && grid.RunningIndex == 0 && !File.Exists(inputs),
                    "Paused wait retains the running row and sends no next-step input");
                play.PerformClick();
                WaitForUi(() => !stop.Enabled, 3000);
                Check(play.Text == "Bắt đầu" && File.ReadAllLines(inputs).Length == 1,
                    "Resume continues the same run and sends the next action once");
                File.Delete(inputs);
                play.PerformClick();
                WaitForUi(() => grid.RunningIndex == 0, 3000);
                play.PerformClick();
                stop.PerformClick();
                WaitForUi(() => play.Text == "Bắt đầu", 3000);
                Check(!File.Exists(inputs) && log.Text.Contains("Đã dừng."), "Stop cancels a paused run");
            }
            using (var control = new PlaybackControl())
            using (var ready = new ManualResetEventSlim())
            {
                var time = Task.Run(() => control.Run(() => {
                    using (var deadline = new PlaybackControl.Deadline(CancellationToken.None, 1))
                    {
                        control.Toggle();
                        ready.Set();
                        Expect<OperationCanceledException>(() => PlaybackControl.Wait(2000, deadline.Token));
                    }
                }));
                Check(ready.Wait(3000) && !time.Wait(1200), "A search deadline does not expire while paused");
                control.Toggle();
                Check(time.Wait(3000), "A paused deadline resumes counting");
            }
        }
        finally { File.Delete(inputs); }
    }

    private static void WaitForUi(Func<bool> done, int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(10); }
    }

    private static void VerifyEnglishPreference(string root)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        string settings = Path.Combine(root, "MiniHero.settings.json");
        try
        {
            using (var form = new MainWindow())
            {
                form.Show();
                var dialog = (Form)window.GetField("settingsDialog", fields).GetValue(form);
                var tab = dialog.Controls.OfType<TabControl>().Single().TabPages.Cast<TabPage>().Single(page => page.Text == "Giao diện");
                dialog.Shown += (sender, args) => dialog.BeginInvoke((Action)(() => {
                    ((TabControl)tab.Parent).SelectedTab = tab;
                    tab.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<FlowLayoutPanel>()
                        .SelectMany(row => row.Controls.OfType<ComboBox>()).Single().SelectedIndex = 1;
                    ((Button)dialog.AcceptButton).PerformClick();
                }));
                form.MainMenuStrip.Items[3].PerformClick();
            }
            using (var form = new MainWindow())
            {
                form.Show();
                var play = (Button)window.GetField("playButton", fields).GetValue(form);
                var stop = (Button)window.GetField("stop", fields).GetValue(form);
                var action = (ComboBox)window.GetField("action", fields).GetValue(form);
                var grid = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
                Check(play.Text == "Play" && stop.Text == "Stop (Esc)" && form.MainMenuStrip.Items[0].Text == "&File" &&
                    action.Items.Contains("Find image and click") && grid.Columns[0].HeaderText == "Step",
                    "English preference persists and localizes playback, menus, the editor and step grid");
                ((ToolStripMenuItem)form.MainMenuStrip.Items[4]).DropDownItems[1].PerformClick();
                var schedule = (Form)window.GetField("aiSchedulePanel", fields).GetValue(form);
                Check(schedule.Text.StartsWith("AI Schedule"), "The AI schedule uses the selected interface language");
                schedule.Close();
            }
        }
        finally { File.Delete(settings); }
    }

    private static void VerifyImportedAiSchedule(string root)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        string folder = Path.Combine(root, "imported-ai-fixture");
        Directory.CreateDirectory(folder);
        string parent = Path.Combine(folder, "AI - Lịch thử.json");
        string child = Path.Combine(folder, "steps.json");
        string inputs = Path.Combine(root, "inputs.txt");
        string settings = Path.Combine(root, "MiniHero.settings.json");
        var mission = new Mission { Version = 6, Repeats = 1, Timeout = 5, Steps = new List<MissionStep> {
            new MissionStep { Name = "Chạy bước con", Action = "json", JsonPath = "steps.json" } } };
        File.WriteAllText(parent, MissionRunner.Json.Serialize(mission));
        mission.Steps[0] = new MissionStep { Name = "Bấm phím", Action = "key", KeyCode = 66 };
        File.WriteAllText(child, MissionRunner.Json.Serialize(mission));
        File.Delete(inputs);
        try
        {
            int index;
            using (var form = new MainWindow())
            {
                form.Show();
                ((System.Windows.Forms.Timer)window.GetField("aiTimer", fields).GetValue(form)).Stop();
                ((TextBox)window.GetField("adbPath", fields).GetValue(form)).Text = Path.Combine(root, "FakeAdb.exe");
                var register = window.GetMethod("RegisterAiFile", fields);
                index = (int)register.Invoke(form, new object[] { parent });
                var schedule = (AiJobSchedule)window.GetMethod("AiScheduleFor", fields).Invoke(form, new object[] { index });
                Check(!schedule.Enabled && (int)register.Invoke(form, new object[] { parent }) == index,
                    "Import registers one disabled schedule per file");
                window.GetMethod("OpenAiSchedule", fields).Invoke(form, new object[] { index });
                var panel = (Form)window.GetField("aiSchedulePanel", fields).GetValue(form);
                Application.DoEvents();
                var layout = panel.Controls.OfType<TableLayoutPanel>().Single();
                var list = layout.Controls.OfType<ListView>().Single();
                Check(list.Items[index].Selected && list.Items[index].Text == Path.GetFileNameWithoutExtension(parent),
                    "Import selects the new JSON in the separate schedule panel");
                var options = layout.Controls.OfType<FlowLayoutPanel>().Single();
                options.Controls.OfType<CheckBox>().Single().Checked = true;
                options.Controls.OfType<NumericUpDown>().Single().Value = 23;
                options.Controls.OfType<Button>().Single(button => button.Text == "Lưu lịch").PerformClick();
                panel.Close();
            }

            mission.Steps[0].KeyCode = 62;
            File.WriteAllText(child, MissionRunner.Json.Serialize(mission));
            using (var form = new MainWindow())
            {
                form.Show();
                ((System.Windows.Forms.Timer)window.GetField("aiTimer", fields).GetValue(form)).Stop();
                var schedule = (AiJobSchedule)window.GetMethod("AiScheduleFor", fields).Invoke(form, new object[] { index });
                Check(schedule.Enabled && schedule.Minutes == 23 && schedule.NextUtcTicks > DateTime.UtcNow.Ticks,
                    "The imported schedule is restored when reopening the app");
                schedule.NextUtcTicks = DateTime.UtcNow.AddMinutes(-1).Ticks;
                var task = (Task)window.GetMethod("TickAiSchedule", fields).Invoke(form, null);
                var clock = Stopwatch.StartNew();
                while (!task.IsCompleted && clock.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
                Check(task.IsCompleted, "The due scheduled run completes");
                task.GetAwaiter().GetResult();
                var log = (RichTextBox)window.GetField("log", fields).GetValue(form);
                Check(File.Exists(inputs) && File.ReadAllLines(inputs).SequenceEqual(new[] {
                    "-s " + Device + " shell input keyboard keyevent 62" }) &&
                    log.Text.Contains("Đã kết thúc lượt AI - Lịch thử") && schedule.NextUtcTicks > DateTime.UtcNow.Ticks,
                    "A due imported schedule runs the latest relative child JSON and advances its next time");
                window.GetMethod("OpenAiSchedule", fields).Invoke(form, new object[] { index });
                var panel = (Form)window.GetField("aiSchedulePanel", fields).GetValue(form);
                Application.DoEvents();
                var options = panel.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<FlowLayoutPanel>().Single();
                options.Controls.OfType<Button>().Single(button => button.Text == "Xóa lịch đã chọn").PerformClick();
                Check(File.Exists(parent) && File.Exists(child) &&
                    !File.ReadAllText(settings).Contains("Lịch thử.json"),
                    "Removing a schedule preserves its original files");
                var arena = (AiJobSchedule)window.GetMethod("AiScheduleFor", fields).Invoke(form, new object[] { 0 });
                var ruins = (AiJobSchedule)window.GetMethod("AiScheduleFor", fields).Invoke(form, new object[] { 1 });
                arena.Set(true, 5, DateTime.UtcNow);
                ruins.Set(true, 7, DateTime.UtcNow);
                window.GetMethod("OpenAiSchedule", fields).Invoke(form, new object[] { 0 });
                options.Controls.OfType<Button>().Single(button => button.Text == "Xóa lịch đã chọn").PerformClick();
                Check(!arena.Enabled && arena.NextUtcTicks == 0 && ruins.Enabled,
                    "Deleting a built-in job clears only its own timer");
                var pending = (bool[])window.GetField("immediateAi", fields).GetValue(form);
                pending[0] = true;
                window.GetMethod("RegisterAiFile", fields).Invoke(form, new object[] { parent });
                window.GetMethod("OpenAiSchedule", fields).Invoke(form, new object[] { index });
                Check(options.Controls.OfType<Button>().Single(button => button.Text == "Xóa tất cả lịch").Enabled,
                    "The schedule panel offers bulk removal when schedules exist");
                Check((bool)window.GetMethod("DeleteAiSchedules", fields).Invoke(form, new object[] { null }) &&
                    !pending.Any(value => value) && !ruins.Enabled && ruins.NextUtcTicks == 0 &&
                    File.Exists(parent) && File.Exists(child) && !File.ReadAllText(settings).Contains("Lịch thử.json"),
                    "Bulk removal clears timers and queued runs while preserving all JSON files");
                panel.Close();
            }
        }
        finally
        {
            File.Delete(parent);
            File.Delete(child);
            File.Delete(inputs);
            File.Delete(settings);
        }
    }

    private static void VerifyAppPreferences(string root)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        string path = Path.Combine(root, "MiniHero.settings.json");
        Func<MainWindow, string, object> field = (form, name) => typeof(MainWindow).GetField(name, fields).GetValue(form);
        int tableHeight;
        try
        {
            using (var form = new MainWindow())
            {
                form.Show();
                Application.DoEvents();
                ((CheckBox)field(form, "autoWait")).Checked = false;
                ((NumericUpDown)field(form, "defaultWait")).Value = 2400;
                ((NumericUpDown)field(form, "defaultImageWait")).Value = 1750;
                ((NumericUpDown)field(form, "repeats")).Value = 8;
                ((CheckBox)field(form, "randomClick")).Checked = true;
                ((TextBox)field(form, "adbPath")).Text = Path.Combine(root, "FakeAdb.exe");
                var view = form.MainMenuStrip.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "&Hiển thị");
                view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Đường kẻ bảng").Checked = false;
                view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Nút Mở JSON").Checked = true;
                Control divider = form.Controls.Find("paneDivider", true).Single();
                var grab = new MouseEventArgs(MouseButtons.Left, 1, 20, 4, 0);
                var move = new MouseEventArgs(MouseButtons.Left, 0, 20, 65, 0);
                typeof(Control).GetMethod("OnMouseDown", fields).Invoke(divider, new object[] { grab });
                typeof(Control).GetMethod("OnMouseMove", fields).Invoke(divider, new object[] { move });
                typeof(Control).GetMethod("OnMouseUp", fields).Invoke(divider, new object[] { grab });
                tableHeight = ((MainWindow.StepGrid)field(form, "steps")).Height;
                form.Close();
            }
            Check(File.Exists(path), "Closing writes the app preferences beside the executable");
            using (var form = new MainWindow())
            {
                form.Show();
                Application.DoEvents();
                var steps = (MainWindow.StepGrid)field(form, "steps");
                var journal = (RichTextBox)field(form, "log");
                var buttons = form.Controls.OfType<TableLayoutPanel>().SelectMany(panel => panel.Controls.OfType<FlowLayoutPanel>())
                    .SelectMany(panel => panel.Controls.OfType<Button>());
                Check(!steps.GridLines && buttons.Any(button => button.Text == "Mở JSON" && button.Visible) &&
                    Math.Abs(steps.Height - tableHeight) <= 2 && steps.Height > journal.Height,
                    "Reopening restores the divider ratio and display choices");
                Check(!((CheckBox)field(form, "autoWait")).Checked && ((NumericUpDown)field(form, "defaultWait")).Value == 2400 &&
                    ((NumericUpDown)field(form, "defaultImageWait")).Value == 1750 && ((NumericUpDown)field(form, "repeats")).Value == 8 &&
                    ((CheckBox)field(form, "randomClick")).Checked && ((TextBox)field(form, "adbPath")).Text == Path.Combine(root, "FakeAdb.exe"),
                    "Reopening restores app wait defaults, blank mission run defaults and the ADB path");
                var mission = new Mission { Version = 6, Repeats = 2, Timeout = 20, Steps = new List<MissionStep>() };
                typeof(MainWindow).GetMethod("ApplyMission", fields).Invoke(form, new object[] { mission });
                Check(((NumericUpDown)field(form, "repeats")).Value == 2 && !((CheckBox)field(form, "randomClick")).Checked,
                    "Opened missions continue using their own run settings");
            }
            File.WriteAllText(path, "{ invalid JSON");
            using (var form = new MainWindow())
                Check(((NumericUpDown)field(form, "defaultWait")).Value == 1000, "Invalid app preferences fall back to defaults");
        }
        finally
        {
            File.Delete(path);
            File.Delete(Path.Combine(root, "MiniHero.session.json"));
        }
    }

    private static void VerifyBlankStartup(string root)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        Func<MainWindow, string, object> field = (form, name) => window.GetField(name, fields).GetValue(form);
        string path = Path.Combine(root, "session-fixture.json");
        string settings = Path.Combine(root, "MiniHero.settings.json");
        string session = Path.Combine(root, "MiniHero.session.json");
        using (var bitmap = new Bitmap(40, 40))
        {
            var step = new MissionStep { Name = "Tìm chữ", Action = "find", Width = 40, Height = 40, TemplateWidth = 24,
                TemplateHeight = 24, Template = ScreenTemplate.Capture(bitmap, new Rectangle(0, 0, 24, 24)),
                ImagePostWait = 1000, RecognizeText = true, TextToFind = "Chúc mừng nhận" };
            var mission = new Mission { Version = 6, Timeout = 20, Repeats = 1,
                Steps = new List<MissionStep> { new MissionStep { Name = "Chờ", Action = "wait", Delay = 1000 }, step } };
            File.WriteAllText(path, MissionRunner.Json.Serialize(mission));
        }
        string original = File.ReadAllText(path);
        try
        {
            using (var form = new MainWindow())
            {
                form.Show();
                window.GetMethod("ApplyMission", fields).Invoke(form, new object[] { MissionRunner.LoadFile(path) });
                window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 1 });
                window.GetMethod("BeginStepEdit", fields).Invoke(form, null);
                ((NumericUpDown)field(form, "postWait")).Value = 2600;
                ((NumericUpDown)field(form, "matchTimeout")).Value = 14;
                window.GetMethod("SaveStepEdit", fields).Invoke(form, null);
                ((NumericUpDown)field(form, "repeats")).Value = 7;
                ((NumericUpDown)field(form, "defaultImageWait")).Value = 2100;
                File.WriteAllText(session, MissionRunner.Json.Serialize(new { Mission = MissionRunner.LoadFile(path), SourcePath = path, SelectedStep = 1, HasUnwrittenChanges = false }));
                form.Close();
            }
            using (var form = new MainWindow())
            {
                form.Show();
                Application.DoEvents();
                var steps = (MainWindow.StepGrid)field(form, "steps");
                var items = (List<MissionStep>)field(form, "items");
                Check(items.Count == 0 && steps.SelectedIndices.Length == 0 && field(form, "missionPath") == null &&
                    ((PictureBox)field(form, "preview")).Image == null,
                    "Startup leaves the mission and preview blank even with a previous session file");
                Check(((NumericUpDown)field(form, "defaultImageWait")).Value == 2100,
                    "Startup retains the app's image wait setting");
                window.GetMethod("ApplyMission", fields).Invoke(form, new object[] { MissionRunner.LoadFile(path) });
                Check(items.Count == 2 && items[1].ImagePostWait == 1000 && items[1].RecognizeText,
                    "The user can open the original saved mission with its step settings intact");
                var dialog = (Form)field(form, "settingsDialog");
                dialog.Show(form);
                var reset = dialog.Controls.OfType<FlowLayoutPanel>().SelectMany(panel => panel.Controls.OfType<Button>())
                    .Single(button => button.Text == "Khôi phục mặc định");
                reset.PerformClick();
                Check(((NumericUpDown)field(form, "repeats")).Value == 1 &&
                    ((NumericUpDown)field(form, "defaultWait")).Value == 1000 &&
                    ((NumericUpDown)field(form, "defaultImageWait")).Value == 1500 &&
                    items[1].ImagePostWait == 1000,
                    "Reset restores numeric settings without changing individual steps");
                dialog.Hide();
                form.Close();
            }
            using (var form = new MainWindow())
            {
                form.Show();
                Application.DoEvents();
                Check(((NumericUpDown)field(form, "repeats")).Value == 1 &&
                    ((NumericUpDown)field(form, "defaultImageWait")).Value == 1500 &&
                    File.ReadAllText(path) == original,
                    "Reset persists across restarts and leaves the original mission file intact");
            }
        }
        finally
        {
            File.Delete(path);
            File.Delete(settings);
            File.Delete(session);
        }
    }

    private static void ShowEditor(MainWindow form)
    {
        form.Show();
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        ((CheckBox)typeof(MainWindow).GetField("editPanelToggle", fields).GetValue(form)).Checked = true;
        Application.DoEvents();
    }

    private static void VerifyEditorToggle(MainWindow form)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        var steps = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
        var toggle = (CheckBox)window.GetField("editPanelToggle", fields).GetValue(form);
        var preview = (PictureBox)window.GetField("preview", fields).GetValue(form);
        var log = (RichTextBox)window.GetField("log", fields).GetValue(form);
        var check = (Button)window.GetField("checkButton", fields).GetValue(form);
        var stop = (Button)window.GetField("stop", fields).GetValue(form);
        var newStep = (Button)window.GetField("newStepButton", fields).GetValue(form);
        var tools = (Button[])window.GetField("stepTools", fields).GetValue(form);
        var copy = (ToolStripMenuItem)window.GetField("copyStepCommand", fields).GetValue(form);
        var run = toggle.Parent.Controls.OfType<Button>().Single(button => button.Text == "Bắt đầu");
        Color offColor = toggle.BackColor;
        Check(!toggle.Checked && toggle.Text == "Chỉnh sửa" && steps.Visible && !newStep.Visible &&
            tools.All(button => button.Visible) && preview.Visible && log.Visible &&
            new ButtonBase[] { run, stop, check, toggle }.All(button => button.Visible && button.Height == toggle.Height &&
                button.FlatStyle == FlatStyle.Flat && button.FlatAppearance.BorderSize == 0),
            "The table and tools are visible by default while the editing fields start hidden");

        var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
        for (int i = 0; i < 60; i++) items.Add(new MissionStep { AutoName = true, Action = "wait", Delay = 1000 });
        window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
        Application.DoEvents();
        int compactLogTop = log.RectangleToScreen(log.ClientRectangle).Top;
        int tableBottom = steps.Parent.PointToScreen(steps.Location).Y + steps.Height;
        Check(compactLogTop - tableBottom >= 0 && compactLogTop - tableBottom <= 50 &&
            Math.Abs(log.Height - steps.Height) <= 2 && log.Width == steps.Width &&
            log.Parent.PointToScreen(log.Location).X == steps.Parent.PointToScreen(steps.Location).X && log.Font.Size > 9f,
            "The mission table and journal split the available area equally and align");
        Control divider = form.Controls.Find("paneDivider", true).Single();
        Action<string, int, int> mouse = (eventName, clicks, y) => typeof(Control).GetMethod(eventName, fields)
            .Invoke(divider, new object[] { new MouseEventArgs(MouseButtons.Left, clicks, divider.Width / 2, y, 0) });
        int defaultHeight = steps.Height;
        mouse("OnMouseDown", 1, 4);
        mouse("OnMouseMove", 0, 64);
        mouse("OnMouseUp", 1, 4);
        Check(Math.Abs(steps.Height - defaultHeight - 60) <= 2 && steps.Height > log.Height,
            "Dragging the journal divider down enlarges the table");
        mouse("OnMouseDown", 1, 4);
        mouse("OnMouseMove", 0, -96);
        mouse("OnMouseUp", 1, 4);
        Check(Math.Abs(steps.Height - defaultHeight + 40) <= 2 && steps.Height < log.Height,
            "Dragging the journal divider up enlarges the journal");
        mouse("OnMouseDoubleClick", 2, 4);
        Check(Math.Abs(steps.Height - log.Height) <= 2, "Double-clicking the journal divider restores the equal split");
        var view = form.MainMenuStrip.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "&Hiển thị");
        var journalOption = view.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Nhật ký");
        journalOption.Checked = false;
        Check(!divider.Visible && !log.Visible && steps.Height > defaultHeight, "Hiding the journal hides its divider and expands the table");
        journalOption.Checked = true;
        Check(divider.Visible && Math.Abs(steps.Height - log.Height) <= 2, "Showing the journal restores the divider and split");
        Check(check.Enabled && copy.Enabled && steps.SelectedIndices.Length == 1,
            "The table stays selectable and can check a step while the editing fields are hidden");
        check.PerformClick();
        Check(log.Text.Contains("Kiểm tra bước “B1”"), "Checking the selected step still runs with editing off");
        int tableHeight = steps.Height;
        toggle.Checked = true;
        Check(newStep.Visible && toggle.Text == "Chỉnh sửa" && toggle.BackColor != offColor && steps.Height < tableHeight,
            "The switch opens the editing fields and uses color to show its state");
        Check(log.RectangleToScreen(log.ClientRectangle).Top > compactLogTop, "The log area starts below the visible editor");
        int editingTableHeight = steps.Height;
        form.Height += 110;
        Application.DoEvents();
        steps.EnsureRowVisible(59);
        Check(steps.Height > editingTableHeight && Math.Abs(log.Height - steps.Height) <= 2 && steps.FirstDisplayedScrollingRowIndex > 0,
            "Resizing with the editor open preserves the equal split and the table scrolls");
        toggle.Checked = false;
        Check(!newStep.Visible && steps.Visible && tools.All(button => button.Visible) && steps.Rows.Count == 60 &&
            steps.Height > tableHeight && Math.Abs(log.Height - steps.Height) <= 2 && steps.SelectedIndices[0] == 0,
            "Turning editing off preserves the tools, steps and selection and returns space to both halves");
        form.Size = form.MinimumSize;
        toggle.Checked = true;
        Application.DoEvents();
        var lastTool = tools.Last();
        Check(lastTool.PointToScreen(new Point(0, lastTool.Height)).Y <=
            steps.PointToScreen(new Point(0, steps.Height)).Y + steps.Margin.Bottom,
            "The full step tool rail still fits with the editor open at minimum size");

        toggle.Checked = false;
        int normalJournalHeight = log.Height;
        items[0] = new MissionStep { Name = "B1", Action = "find", ImageName = "phiêu lưu",
            ImagePostWait = 1000, RepeatMode = StepRepeatMode.UntilNextImage };
        items[1] = new MissionStep { Name = "B2", Action = "find",
            ImageName = "Nhấn bất kỳ đâu để đóng thông báo kết quả trận đấu" };
        window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
        window.GetMethod("BeginStepEdit", fields).Invoke(form, null);
        Application.DoEvents();
        var repeatOptions = (Control)window.GetField("stepRepeatOptions", fields).GetValue(form);
        var editorHost = (Panel)repeatOptions.Parent.Parent;
        Check(repeatOptions.Visible && repeatOptions.Parent.Height <= editorHost.ClientSize.Height &&
            !editorHost.VerticalScroll.Visible && log.Height < normalJournalHeight && log.Height > 0,
            "The full image editor fits at minimum window size by shortening the journal");
        window.GetMethod("EndStepEdit", fields).Invoke(form, null);
        toggle.Checked = false;
        Check(log.Height == normalJournalHeight, "Closing the editor restores the previous journal split");
    }

    private static void VerifyLongListPainting(MainWindow form)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        var steps = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
        var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
        for (int i = 0; i < 350; i++) items.Add(new MissionStep { AutoName = true, Action = "wait", Delay = 1000 });
        window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 170 });
        window.GetMethod("BeginStepEdit", fields).Invoke(form, null);
        form.Height += 120;
        Application.DoEvents();
        Check(steps.Enabled && !steps.TabStop && steps.Rows.Count == 350,
            "Editing locks row input while the long list keeps painting enabled");
        steps.EnsureRowVisible(171);
        using (var snapshot = new Bitmap(steps.Width, steps.Height))
        {
            steps.DrawToBitmap(snapshot, new Rectangle(Point.Empty, steps.Size));
            Rectangle bounds = steps.GetRowDisplayRectangle(171, false);
            bool paintedText = Enumerable.Range(5, 36).Any(x => Enumerable.Range(bounds.Top + 4, bounds.Height - 6).Any(y => {
                Color pixel = snapshot.GetPixel(x, y);
                return pixel.R < 120 && pixel.G < 120 && pixel.B < 120;
            }));
            Check(paintedText, "A scrolled row in the long list visibly renders while editing");
        }
        int beforeMinimize = steps.FirstDisplayedScrollingRowIndex;
        steps.RunningIndex = 310;
        form.WindowState = FormWindowState.Minimized;
        steps.CenterRunningRow();
        Check(steps.FirstDisplayedScrollingRowIndex == beforeMinimize,
            "A running step leaves scrolling alone while the window is minimized");
        form.WindowState = FormWindowState.Normal;
        steps.CenterRunningRow();
        Check(steps.GetRowDisplayRectangle(310, false).Height > 0,
            "The running step is visible again after restoring the window");
    }

    private static void VerifyRightClickAndKey(Adb adb, string logPath)
    {
        var right = new MissionStep { Name = "Phải", Action = "right-click", Width = 100, Height = 200, X = 25, Y = 45,
            MousePostWait = 160 };
        var key = new MissionStep { Name = "Phím", Action = "key", KeyCode = 66 };
        var mission = new Mission { Version = 6, Repeats = 1, Timeout = 1, Steps = new List<MissionStep> { right, key } };
        mission = MissionRunner.Load(MissionRunner.Json.Serialize(mission));
        MissionRunner.CheckStep(adb, Device, mission.Steps[1], s => { }, CancellationToken.None);
        Check(!File.Exists(logPath), "Checking a keyboard step does not send a key");
        var clock = Stopwatch.StartNew();
        long clickedAt = -1, nextAt = -1;
        MissionRunner.Run(adb, Device, mission, message => {
            if (message.Contains("Đã gửi click chuột phải")) clickedAt = clock.ElapsedMilliseconds;
            if (message.Contains("bước 2/2")) nextAt = clock.ElapsedMilliseconds;
        }, CancellationToken.None);
        Check(File.ReadAllLines(logPath).SequenceEqual(new[] { "MiniHeroMouse 25 45", "-s " + Device + " shell input keyboard keyevent 66" }),
            "A right click and a key use distinct Android commands after a JSON round trip");
        Check(clickedAt >= 0 && nextAt - clickedAt >= 150, "The integrated mouse wait runs before the next step");
        File.Delete(logPath);
        mission.Steps = new List<MissionStep> { new MissionStep { Name = "Esc cũ", Action = "key", KeyCode = 111 } };
        MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None);
        Check(File.ReadAllLines(logPath).SequenceEqual(new[] { "-s " + Device + " shell input keyboard keyevent 4" }),
            "Legacy Esc steps send Android Back instead of the raw Escape key");
        File.Delete(logPath);
    }

    private static void VerifyMouseWheel(Adb adb, string logPath)
    {
        var down = new MissionStep { Name = "Cuộn xuống", Action = "scroll", WheelNotches = -3, UseNativeWheel = true };
        var up = new MissionStep { Name = "Cuộn lên", Action = "scroll", WheelNotches = 2,
            Width = 100, Height = 200, X = 22, Y = 45, UseNativeWheel = true };
        var mission = new Mission { Version = 6, Repeats = 1, Timeout = 1, Steps = new List<MissionStep> { down, up } };
        mission = MissionRunner.Load(MissionRunner.Json.Serialize(mission));
        MissionRunner.CheckStep(adb, Device, mission.Steps[0], s => { }, CancellationToken.None);
        Check(!File.Exists(logPath), "Checking a mouse wheel step does not send input");
        MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None);
        Check(File.ReadAllLines(logPath).SequenceEqual(new[] { "MiniHeroMouse 50 100 -3", "MiniHeroMouse 22 45 2" }),
            "Mouse wheel steps keep direction, notch count and optional coordinates through JSON");
        File.Delete(logPath);
        var swipeMission = MissionRunner.Load("{\"Version\":6,\"Repeats\":1,\"Timeout\":1,\"Steps\":[{\"Name\":\"Cuộn xuống\",\"Action\":\"scroll\",\"WheelNotches\":-3}]}");
        var swipeUp = up.Copy();
        swipeUp.UseNativeWheel = false;
        swipeUp.Y = 190;
        swipeUp.WheelNotches = 6;
        swipeMission.Steps.Add(swipeUp);
        MissionRunner.Run(adb, Device, swipeMission, s => { }, CancellationToken.None);
        string swipe = "-s " + Device + " shell input touchscreen swipe ";
        Check(File.ReadAllLines(logPath).SequenceEqual(new[] {
            swipe + "50 100 50 34 320", swipe + "22 111 22 199 370", swipe + "22 155 22 199 270" }),
            "Existing wheel steps use touch swipes by default, in the requested direction and within the screen");
        File.Delete(logPath);
        mission.Steps[1].Width = 99;
        Expect<InvalidOperationException>(() => MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None, 1));
        Check(!File.Exists(logPath), "An explicit wheel position requires the matching screen size");
    }

    private static void VerifyDragDirections(Adb adb, string logPath)
    {
        var endpoints = new[] { new Point(20, 80), new Point(80, 80), new Point(50, 20), new Point(50, 160) };
        var mission = new Mission { Version = 6, Timeout = 4, Repeats = 1, Steps = endpoints.Select(end => new MissionStep {
            Name = "Vuốt", Action = "drag", Width = 100, Height = 200, X = 50, Y = 80, EndX = end.X, EndY = end.Y,
            DragDurationMs = 550 }).ToList() };
        mission = MissionRunner.Load(MissionRunner.Json.Serialize(mission));
        MissionRunner.CheckStep(adb, Device, mission.Steps[0], s => { }, CancellationToken.None);
        Check(!File.Exists(logPath), "Checking a drag verifies the screen without sending input");
        MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None);
        Check(File.ReadAllLines(logPath).SequenceEqual(endpoints.Select(end =>
            "-s " + Device + " shell input touchscreen swipe 50 80 " + end.X + " " + end.Y + " 550")),
            "Drag steps round-trip and send a touchscreen swipe in all four directions");
        File.Delete(logPath);
        mission.Steps[0].Width = 110;
        Expect<InvalidOperationException>(() => MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None));
        Check(!File.Exists(logPath), "A drag is blocked when the emulator resolution has changed");
    }

    private static void VerifyDragEditor(MainWindow form)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        var preview = (PictureBox)window.GetField("preview", fields).GetValue(form);
        var duration = (NumericUpDown)window.GetField("dragDuration", fields).GetValue(form);
        var steps = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
        var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
        window.GetMethod("SelectNewAction", fields).Invoke(form, new object[] { "drag" });
        window.GetMethod("ReplacePreview", fields).Invoke(form, new object[] { new Bitmap(100, 200), Device });
        Application.DoEvents();
        Rectangle bounds = (Rectangle)window.GetMethod("ImageBounds", fields).Invoke(form, null);
        var start = new Point(bounds.Left + bounds.Width * 3 / 4, bounds.Top + bounds.Height / 2);
        var end = new Point(bounds.Left + bounds.Width / 4, start.Y);
        typeof(Control).GetMethod("OnMouseDown", fields).Invoke(preview, new object[] { new MouseEventArgs(MouseButtons.Left, 1, start.X, start.Y, 0) });
        typeof(Control).GetMethod("OnMouseUp", fields).Invoke(preview, new object[] { new MouseEventArgs(MouseButtons.Left, 1, end.X, end.Y, 0) });
        Check(duration.Visible && duration.Enabled && duration.Value == 400, "The drag editor defaults to a 400 ms gesture");
        duration.Value = 650;
        window.GetMethod("AddStep", fields).Invoke(form, null);
        Check(items.Count == 1 && items[0].Action == "drag" && items[0].X > items[0].EndX && items[0].Y == items[0].EndY &&
            items[0].DragDurationMs == 650 && ((string)steps.Rows[0].Cells[2].Value).Contains("→"),
            "Holding and dragging on the preview records start and end coordinates and duration");
        window.GetMethod("BeginStepEdit", fields).Invoke(form, null);
        duration.Value = 800;
        int originalEnd = items[0].EndX;
        window.GetMethod("SaveStepEdit", fields).Invoke(form, null);
        Check(items[0].EndX == originalEnd && items[0].DragDurationMs == 800, "Editing drag speed keeps its existing path");
    }

    private static void VerifyPhysicalKeyEditor(MainWindow form)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        var picker = (TextBox)window.GetField("keyPicker", fields).GetValue(form);
        var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
        var steps = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
        window.GetMethod("SelectNewAction", fields).Invoke(form, new object[] { "key" });
        Check(picker.Visible && picker.Enabled && picker.Focused && picker.Text.Contains("nhấn phím"),
            "A new keyboard step focuses the capture field without defaulting to a key");

        Func<Keys, bool> press = key => {
            Message message = Message.Create(picker.Handle, 0x0100, new IntPtr((int)key), IntPtr.Zero);
            return picker.PreProcessMessage(ref message);
        };
        Check(press(Keys.A) && picker.Text == "A" && press(Keys.Escape) && picker.Text == "Esc / Quay lại",
            "Letter and Escape key messages are captured directly in the keyboard step");
        window.GetMethod("AddStep", fields).Invoke(form, null);
        Check(items.Count == 2 && items[0].KeyCode == 4 && (string)steps.Rows[0].Cells[2].Value == "Esc / Quay lại",
            "The captured key is stored in the mission and displayed in the task row");

        steps.SelectRow(0);
        window.GetMethod("BeginStepEdit", fields).Invoke(form, null);
        Check(picker.Text == "Esc / Quay lại" && press(Keys.NumPad7) && picker.Text == "Numpad 7" && items[0].KeyCode == 4,
            "The capture field keeps old keys readable and updates the draft with a numpad key");
        window.GetMethod("SaveStepEdit", fields).Invoke(form, null);
        Check(items[0].KeyCode == 151 && !picker.Enabled && picker.Text == "Numpad 7",
            "Saving the draft commits the Android key and restores the read-only field");
    }

    private static void VerifyBeachRoutePriority()
    {
        var goal = new Point(318, 234);
        var locked = new HashSet<Point> { new Point(276, 297) };
        var enemy = new Point(233, 360);
        var openTile = new Point(403, 360);
        var terrain = new HashSet<Point> { openTile, new Point(361, 297), new Point(403, 234) };
        Check(BeachExplorer.RouteCosts(goal, terrain)[openTile] == 3,
            "Ruins estimate the number of tiles to open along the path");
        Check(!BeachExplorer.ChooseBlockingEnemy(goal, openTile, terrain, locked, new[] { enemy }, 2).HasValue,
            "Ruins prefer spending three stamina on open tiles to spending four on combat and tiles");
        Check(BeachExplorer.ChooseBlockingEnemy(goal, openTile, terrain, locked, new[] { enemy }, 0) == enemy,
            "Ruins use a blue card when it makes the route cheaper");
        Check(!BeachExplorer.ChooseBlockingEnemy(goal, new Point(403, 234), terrain, locked, new[] { enemy }, 0).HasValue,
            "An open tile beside the gate wins over a closer locked neighbor");
        Check(!BeachExplorer.ChooseBlockingEnemy(goal, openTile, terrain, locked,
            new[] { enemy, new Point(318, 360) }, 0).HasValue,
            "Ruins do not assume a tile shared by two enemy locks opens after one fight");
        var revealed = new HashSet<Point> { new Point(318, 488) };
        var wood = new Point(276, 424);
        var unrelatedWood = new Point(361, 551);
        var entranceToPath = new Point(318, 360);
        var woodRoute = BeachExplorer.RouteCosts(goal, new[] { entranceToPath, new Point(276, 297) });
        var obstacles = new[] { unrelatedWood, wood };
        var handled = new HashSet<Point>();
        Check(BeachExplorer.ChooseBlockingWood(woodRoute, revealed, obstacles, handled) == wood,
            "Only wood opening a route toward the goal is selected");
        revealed.Add(new Point(361, 424));
        Check(!BeachExplorer.ChooseBlockingWood(woodRoute, revealed, obstacles, handled).HasValue,
            "Wood is left alone when the route is already reachable");
        revealed.Remove(new Point(361, 424));
        handled.Add(wood);
        Check(!BeachExplorer.ChooseBlockingWood(woodRoute, revealed, obstacles, handled).HasValue,
            "Unrelated wood is left alone when the blocking obstacle was already handled");
    }

    private static void VerifyBeachRecognition()
    {
        var closest = new Point(361, 424);
        var alternate = new Point(318, 488);
        var entrance = new Point(276, 805);
        using (var screen = new Bitmap(540, 960))
        using (var grass = new SolidBrush(Color.FromArgb(100, 170, 90)))
        using (var wood = new SolidBrush(Color.FromArgb(161, 100, 46)))
        using (var revealed = new SolidBrush(Color.FromArgb(41, 40, 41)))
        using (Graphics graphics = Graphics.FromImage(screen))
        {
            Check(!BeachExplorer.LooksLikeBoard(screen), "Beach exploration rejects unrelated screens");
            graphics.Clear(Color.FromArgb(41, 69, 41));
            graphics.FillRectangle(Brushes.DeepSkyBlue, 267, 789, 17, 24);
            graphics.FillEllipse(grass, closest.X - 34, closest.Y - 33, 68, 66);
            graphics.FillEllipse(grass, alternate.X - 34, alternate.Y - 33, 68, 66);
            Check(BeachExplorer.LooksLikeBoard(screen) && BeachExplorer.ReadMarker(screen, entrance) == BeachExplorer.Marker.Empty,
                "The beach recognizer uses the entrance but never treats it as loot");
            var opened = new HashSet<Point>();
            Check(!BeachExplorer.ChooseTile(screen, opened).HasValue, "Bright tiles without a revealed neighbor are not clicked");
            graphics.FillEllipse(revealed, 403 - 34, 488 - 33, 68, 66);
            Check(BeachExplorer.ChooseTile(screen, opened) == closest, "Exploration picks the lit tile nearer the goal");
            graphics.FillEllipse(Brushes.Magenta, 361 - 12, 297 - 14, 24, 28);
            Check(BeachExplorer.ReadMarker(screen, new Point(361, 297)) != BeachExplorer.Marker.Loot,
                "A bright effect over covered ground is not clicked as loot");
            opened.Add(closest);
            graphics.FillEllipse(revealed, closest.X - 34, closest.Y - 33, 68, 66);
            graphics.FillEllipse(wood, closest.X - 17, closest.Y - 19, 34, 38);
            Check(BeachExplorer.ReadMarker(screen, closest) == BeachExplorer.Marker.Wood &&
                BeachExplorer.ChooseTile(screen, opened) == alternate, "Wood stays unclicked while the next openable route is chosen");
            graphics.FillEllipse(revealed, alternate.X - 34, alternate.Y - 33, 68, 66);
            graphics.FillEllipse(Brushes.Magenta, alternate.X - 13, alternate.Y - 15, 26, 30);
            Check(BeachExplorer.ReadMarker(screen, alternate) == BeachExplorer.Marker.Loot, "A revealed crystal is available for a separate pickup");
        }
        var mission = MissionRunner.Load("{\"Version\":6,\"Repeats\":1,\"Timeout\":20,\"Steps\":[{\"Name\":\"Beach\",\"Action\":\"beach\",\"BeachTileLimit\":18}]}");
        Check(mission.Steps[0].BeachTileLimit == 18 && MissionRunner.Load(MissionRunner.Json.Serialize(mission)).Steps[0].Action == BeachExplorer.Action,
            "The dynamic beach step and tile limit round-trip through JSON");
    }

    private static void VerifyArenaRotation()
    {
        var legacy = new MissionStep { Action = "arena", ArenaExhaustTickets = true };
        Check(ArenaRunner.CooldownMinutes(legacy) == 7, "Legacy arena JSON uses the new seven-minute rotation");
        var ranked = new Dictionary<int, ArenaRunner.Opponent>
        {
            { 2, new ArenaRunner.Opponent("CườngBTW", Point.Empty, false, true, 2500) },
            { 3, new ArenaRunner.Opponent("merlin", Point.Empty, false, true, 2400) },
            { 4, new ArenaRunner.Opponent("buhyz", Point.Empty, true, true, 2100) }
        };
        var totals = new Dictionary<string, int> { { "CườngBTW", 2 } };
        var times = new Dictionary<string, TimeSpan> { { "CườngBTW", TimeSpan.Zero } };
        TimeSpan cooldown = TimeSpan.FromMinutes(7);
        Check(ArenaRunner.PickArenaRotationTarget(ranked, totals, times, TimeSpan.Zero, cooldown, 2).Key == 3,
            "Arena rotation skips a player on cooldown and chooses Merlin before Buhyz");
        totals["merlin"] = 1;
        times["merlin"] = TimeSpan.FromMinutes(1);
        Check(ArenaRunner.PickArenaRotationTarget(ranked, totals, times, TimeSpan.FromMinutes(2), cooldown, 2).Key == 4,
            "Arena rotation selects Buhyz while the two higher-ranked players recover");
        totals["merlin"] = 2;
        totals["buhyz"] = 2;
        Check(ArenaRunner.PickArenaRotationTarget(ranked, totals, times, TimeSpan.FromMinutes(7), cooldown, 2).Key == 2,
            "Arena rotation returns to the top-ranked opponent at seven minutes");
        using (var panel = new Bitmap(1080, 1920))
        {
            Color blue = Color.FromArgb(24, 173, 226);
            Color gold = Color.FromArgb(246, 182, 25);
            foreach (int x in new[] { 858, 892 })
            {
                panel.SetPixel(x, 582 + 236 * 3, gold);
                panel.SetPixel(x, 582 + 236 * 2, blue);
                panel.SetPixel(x, 582 + 236, blue);
            }
            int row;
            var crush = ArenaRunner.ReadReadyCrushRow(panel, out row);
            Check(crush != null && crush.Quick && row == 3,
                "Above the lead target the arena selects the lowest available blue button");
        }
    }

    private static void VerifyCombinedRecognition(Adb adb, string screenPath, string logPath)
    {
        byte[] original = File.ReadAllBytes(screenPath);
        byte[] sample = Enumerable.Repeat((byte)118, 432).ToArray();
        using (var screen = new Bitmap(500, 160))
        using (var font = new Font("Arial", 36, FontStyle.Bold))
        {
            using (Graphics graphics = Graphics.FromImage(screen))
            {
                graphics.Clear(Color.White);
                graphics.DrawString("Mission complete", font, Brushes.Black, 30, 37);
            }
            screen.Save(screenPath, ImageFormat.Png);
            var step = new MissionStep { Action = "find", Name = "B1", ConfirmButtonText = "MISSION complete",
                Width = 500, Height = 160, TemplateWidth = 18, TemplateHeight = 18, Template = Convert.ToBase64String(sample),
                MatchPercent = 100, MatchTimeoutSeconds = 4 };
            var mission = new Mission { Version = 6, Repeats = 1, Timeout = 4, Steps = new List<MissionStep> { step } };
            mission = MissionRunner.Load(MissionRunner.Json.Serialize(mission));
            Check(mission.Steps[0].RecognizeText && mission.Steps[0].TextToFind == "MISSION complete" &&
                mission.Steps[0].ConfirmButtonText == null, "Legacy image-and-text steps load as image-or-text");
            var messages = new List<string>();
            try
            {
                Check(TextRecognition.Normalize("CHÚC mừng nhận") == "chuc mung nhan", "OCR normalizes Vietnamese accents");
                MissionRunner.CheckStep(adb, Device, mission.Steps[0], messages.Add, CancellationToken.None);
                Check(!File.Exists(logPath) && messages.Any(line => line.Contains("Nhận dạng được chữ “MISSION complete”")),
                    "OCR matches text independently of the image during step checks");
                Point? center = TextRecognition.Find(screen, "mission complete", CancellationToken.None);
                mission.RandomClick = true;
                MissionRunner.Run(adb, Device, mission, messages.Add, CancellationToken.None);
                Check(center.HasValue && File.ReadAllLines(logPath).Single().EndsWith(" " + center.Value.X + " " + center.Value.Y),
                    "A text-only match clicks exactly at its center even when random clicks are enabled");
                File.Delete(logPath);
                mission.RandomClick = false;

                step = mission.Steps[0];
                step.TextToFind = "Nothing here";
                step.Template = ScreenTemplate.Capture(screen, new Rectangle(0, 0, 18, 18));
                messages.Clear();
                MissionRunner.Run(adb, Device, mission, messages.Add, CancellationToken.None);
                Check(File.ReadAllLines(logPath).Length == 1 && messages.Any(line => line.Contains("Độ khớp 100%")),
                    "An image match alone triggers exactly one click with OCR enabled");
                File.Delete(logPath);
                step.TextToFind = "MISSION complete";
                step.SkipImageClick = true;
                messages.Clear();
                MissionRunner.Run(adb, Device, mission, messages.Add, CancellationToken.None);
                Check(!File.Exists(logPath) && messages.Any(line => line.Contains("Độ khớp 100%")),
                    "When both match, the image takes priority and a detection-only step sends no click");
                step.TextToFind = "  ";
                Expect<InvalidDataException>(() => MissionRunner.Validate(mission));
            }
            finally
            {
                File.Delete(logPath);
                File.WriteAllBytes(screenPath, original);
            }
        }
    }

    private static void VerifyAnimatedImage()
    {
        var area = new Rectangle(23, 18, 67, 67);
        Rectangle center = ScreenTemplate.CenterRegion(area);
        var step = new MissionStep { Action = "find", Width = 124, Height = 107,
            TemplateWidth = area.Width, TemplateHeight = area.Height };
        using (var screen = new Bitmap(step.Width, step.Height))
        using (var graphics = Graphics.FromImage(screen))
        {
            graphics.Clear(Color.Black);
            graphics.FillRectangle(Brushes.Green, area);
            graphics.FillRectangle(Brushes.Cyan, center.X, center.Y, center.Width + 1, center.Height + 1);
            step.Template = ScreenTemplate.Capture(screen, area);
            graphics.Clear(Color.Black);
            var shift = new Point(10, 6);
            area.Offset(shift);
            center.Offset(shift);
            graphics.FillRectangle(Brushes.Magenta, area);
            graphics.FillRectangle(Brushes.Cyan, center.X, center.Y, center.Width + 1, center.Height + 1);

            double score;
            Check(!new ScreenTemplate(step).Find(screen, CancellationToken.None, out score).HasValue,
                "Full image rejects a changed border");
            step.AnimatedImage = true;
            step = MissionRunner.Json.Deserialize<MissionStep>(MissionRunner.Json.Serialize(step));
            Point? found = new ScreenTemplate(step).Find(screen, CancellationToken.None, out score);
            Check(step.AnimatedImage && found == new Point(area.X + area.Width / 2, area.Y + area.Height / 2) && score == 100,
                "Animated image retains its mode in JSON and finds the center despite a changed border");
            graphics.Clear(Color.Magenta);
            Check(!new ScreenTemplate(step).Find(screen, CancellationToken.None, out score).HasValue,
                "Animated image mode still rejects an absent icon");
        }
    }

    private static void VerifyMovingTemplate(Adb adb, string screenPath, string logPath)
    {
        var initial = new Rectangle(30, 15, 59, 42);
        var moved = new Rectangle(931, 1517, initial.Width, initial.Height);
        var find = new MissionStep { Name = "Tìm nút thưởng", Action = "find", Width = 1080, Height = 1920,
            TemplateWidth = initial.Width, TemplateHeight = initial.Height, ImageName = "Nút nhận thưởng" };
        using (var screen = new Bitmap(find.Width, find.Height))
        {
            PaintButton(screen, initial);
            find.Template = ScreenTemplate.Capture(screen, initial);
            PaintButton(screen, moved);
            File.Delete(screenPath);
            screen.Save(screenPath, ImageFormat.Png);
        }
        Mission mission = new Mission { Version = 2, Repeats = 1, Timeout = 3, Steps = new List<MissionStep> { find } };
        mission = MissionRunner.Json.Deserialize<Mission>(MissionRunner.Json.Serialize(mission));
        MissionRunner.Validate(mission);
        var messages = new List<string>();
        MissionRunner.CheckStep(adb, Device, mission.Steps[0], messages.Add, CancellationToken.None);
        Check(mission.Steps[0].ImageName == "Nút nhận thưởng" && messages.Any(s => s.Contains("Tìm thấy ảnh “Nút nhận thưởng”") && s.Contains("Độ khớp 100%")) &&
            !File.Exists(logPath), "Template name survives JSON and is reported by preview without tapping");
        messages.Clear();
        MissionRunner.Run(adb, Device, mission, messages.Add, CancellationToken.None);
        Check(File.ReadAllLines(logPath).SequenceEqual(new[] { "-s " + Device + " shell input mouse tap 960 1538" }) &&
            messages.Any(s => s.Contains("Đã gửi click chuột trái tại (960, 1538)")),
            "Moved template gets one mouse click at its new center and logs it");
        File.Delete(logPath);
        File.Delete(screenPath);
        using (var screen = new Bitmap(find.Width, find.Height)) screen.Save(screenPath, ImageFormat.Png);
        mission.Timeout = 1;
        mission.Steps.Add(new MissionStep { Name = "Bước kế tiếp", Action = "tap", Width = find.Width, Height = find.Height, X = 40, Y = 85 });
        mission.Version = 6;
        string formerPerStepSettings = MissionRunner.Json.Serialize(mission).Replace("\"MatchTimeoutSeconds\":5,", "")
            .Replace("\"Action\":\"find\"", "\"Action\":\"find\",\"FindWaitSeconds\":1");
        mission = MissionRunner.Load(formerPerStepSettings);
        Check(mission.Steps[0].MatchTimeoutSeconds == 5, "Old JSON defaults each image step to five seconds");
        mission.Steps[0].MatchTimeoutSeconds = 1;
        messages.Clear();
        MissionRunner.CheckStep(adb, Device, mission.Steps[0], messages.Add, CancellationToken.None);
        Check(!File.Exists(logPath) && messages.Any(s => s.Contains("app sẽ dừng ở bước này") && s.Contains("sau 1 giây")),
            "The check uses the selected step's timeout and explains what happens without clicking");
        messages.Clear();
        mission.Steps[0].MatchTimeoutSeconds = 5;
        var elapsed = Stopwatch.StartNew();
        using (var stop = new CancellationTokenSource(8500))
        {
            Expect<TimeoutException>(() => MissionRunner.Run(adb, Device, mission, messages.Add, stop.Token));
            Check(elapsed.ElapsedMilliseconds >= 4800 &&
                messages.Any(s => s.StartsWith("Đã dò xong ") && !s.StartsWith("Đã dò xong 0 ") && !s.StartsWith("Đã dò xong 1 ")) &&
                !File.Exists(logPath) && !messages.Any(s => s.Contains("Bước kế tiếp")),
                "A required image is searched repeatedly until the configured five seconds expire, then stops the mission");
        }
        string nextScreen = Path.Combine(Path.GetDirectoryName(screenPath), "next-screen.png");
        using (var screen = new Bitmap(find.Width, find.Height))
        {
            PaintButton(screen, moved);
            screen.Save(nextScreen, ImageFormat.Png);
        }
        messages.Clear();
        mission.Steps[0].MatchTimeoutSeconds = 2;
        using (var stop = new CancellationTokenSource(5000))
        {
            MissionRunner.Run(adb, Device, mission, messages.Add, stop.Token);
        }
        Check(File.ReadAllLines(logPath).SequenceEqual(new[] { "-s " + Device + " shell input mouse tap 960 1538", "-s " + Device + " shell input mouse tap 40 85" }),
            "The unchecked step searches again, clicks the image that appears, then continues");
        File.Delete(logPath);
        File.Delete(screenPath);
        using (var screen = new Bitmap(find.Width, find.Height)) screen.Save(screenPath, ImageFormat.Png);

        mission.Steps[0].SkipIfImageMissing = true;
        mission.Steps[0].MatchTimeoutSeconds = 1;
        mission.Steps[0].ImagePostWait = 160;
        mission = MissionRunner.Json.Deserialize<Mission>(MissionRunner.Json.Serialize(mission));
        MissionRunner.Validate(mission);
        messages.Clear();
        MissionRunner.CheckStep(adb, Device, mission.Steps[0], messages.Add, CancellationToken.None);
        Check(!File.Exists(logPath) && messages.Any(s => s.Contains("Bước này sẽ được bỏ qua nếu hết thời gian khi chạy")), "Checking an absent optional image reports skip without clicking");
        messages.Clear();
        var clock = Stopwatch.StartNew();
        long skippedAt = -1, nextAt = -1;
        using (var stop = new CancellationTokenSource(5000)) MissionRunner.Run(adb, Device, mission, message => {
            messages.Add(message);
            if (message.Contains("Đã bỏ qua bước này")) skippedAt = clock.ElapsedMilliseconds;
            if (message.Contains("bước 2/2")) nextAt = clock.ElapsedMilliseconds;
        }, stop.Token);
        Check(messages.Any(s => s.Contains("Chưa tìm thấy ảnh “Nút nhận thưởng”. Đã bỏ qua bước này")) &&
            File.ReadAllLines(logPath).SequenceEqual(new[] { "-s " + Device + " shell input mouse tap 40 85" }) &&
            skippedAt >= 0 && nextAt - skippedAt >= 150,
            "A skipped image still uses its configured post-step wait before continuing");
        File.Delete(logPath);
        mission.Steps[0].Width++;
        Expect<InvalidOperationException>(() => MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None));
        Check(!File.Exists(logPath), "Skip does not swallow a screen dimension error");
    }

    private static void VerifyImageAccuracy()
    {
        using (var image = new Bitmap(12, 12))
        {
            using (Graphics graphics = Graphics.FromImage(image)) graphics.Clear(Color.CornflowerBlue);
            var step = new MissionStep { Name = "Biểu tượng", Action = "find", Width = 12, Height = 12, TemplateWidth = 12, TemplateHeight = 12,
                Template = ScreenTemplate.Capture(image, new Rectangle(0, 0, 12, 12)) };
            for (int x = 0; x < 10; x++) image.SetPixel(x, 0, Color.Gold);
            double percent;
            Point? match = new ScreenTemplate(step).Find(image, CancellationToken.None, out percent);
            Check(match == new Point(6, 6) && Math.Abs(percent - (13400.0 / 144)) < 0.01, "A 93.1% image passes the default 90% cutoff");
            step.MatchPercent = 95;
            Check(!new ScreenTemplate(step).Find(image, CancellationToken.None, out percent).HasValue, "The same image is rejected at a 95% cutoff");
            var mission = new Mission { Version = 5, Repeats = 1, Timeout = 10, Steps = new List<MissionStep> { step } };
            string json = MissionRunner.Json.Serialize(mission);
            Check(MissionRunner.Load(json).Steps[0].MatchPercent == 95, "A custom image matching cutoff survives a JSON round-trip");
            string legacy = json.Replace("\"Version\":5", "\"Version\":4").Replace("\"MatchPercent\":95,", "");
            Check(MissionRunner.Load(legacy).Steps[0].MatchPercent == 90, "Existing image steps open with a 90% cutoff");
            for (int i = 0; i < 42; i++) image.SetPixel(i % 12, i / 12, Color.Gold);
            step.MatchPercent = 75;
            Check(!new ScreenTemplate(step).Find(image, CancellationToken.None, out percent).HasValue, "An image with 70.8% matching samples fails a 75% cutoff");
            step.MatchPercent = 70;
            Check(new ScreenTemplate(step).Find(image, CancellationToken.None, out percent).HasValue && Math.Abs(percent - (10200.0 / 144)) < 0.01,
                "A 70% cutoff accepts an image with 70.8% matching samples");
            step.MatchPercent = 69;
            Expect<InvalidDataException>(() => new ScreenTemplate(step));
        }
    }

    private static void VerifySelectedCheck(MainWindow form, string root)
    {
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var items = (List<MissionStep>)typeof(MainWindow).GetField("items", fields).GetValue(form);
        var steps = (MainWindow.StepGrid)typeof(MainWindow).GetField("steps", fields).GetValue(form);
        var devices = (ComboBox)typeof(MainWindow).GetField("devices", fields).GetValue(form);
        var adbPath = (TextBox)typeof(MainWindow).GetField("adbPath", fields).GetValue(form);
        var log = (RichTextBox)typeof(MainWindow).GetField("log", fields).GetValue(form);
        var repeats = (NumericUpDown)typeof(MainWindow).GetField("repeats", fields).GetValue(form);
        var checkButton = (Button)typeof(MainWindow).GetField("checkButton", fields).GetValue(form);
        var runSelected = (Button)typeof(MainWindow).GetField("runSelectedButton", fields).GetValue(form);
        var stop = (Button)typeof(MainWindow).GetField("stop", fields).GetValue(form);
        var start = (Button)typeof(MainWindow).GetField("playButton", fields).GetValue(form);
        MethodInfo refresh = typeof(MainWindow).GetMethod("RefreshSteps", fields);
        form.Show();
        Application.DoEvents();
        Check(!checkButton.Enabled && !runSelected.Enabled && checkButton.Text == "Kiểm tra bước",
            "Selected-step check and run require an existing step");
        Check(start.BackColor.G > start.BackColor.R && stop.BackColor.R > stop.BackColor.G,
            "Run and Stop have green and red accents");
        items.Add(new MissionStep { Name = "Bước trước", Action = "tap", Width = 1, Height = 1 });
        items.Add(new MissionStep { Name = "Bước đang chọn", Action = "tap", Width = 1080, Height = 1920, X = 24, Y = 42 });
        items.Add(new MissionStep { AutoName = true, Action = "wait", Delay = 20 });
        refresh.Invoke(form, new object[] { 1 });
        adbPath.Text = Path.Combine(root, "FakeAdb.exe");
        devices.Items.Add(Device);
        devices.SelectedIndex = 0;
        var checkTask = (Task)typeof(MainWindow).GetMethod("CheckSelectedStep", fields).Invoke(form, null);
        var watch = Stopwatch.StartNew();
        while (!checkTask.IsCompleted && watch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
        Application.DoEvents();
        Check(checkTask.IsCompleted && !checkTask.IsFaulted && log.Text.Contains("Kiểm tra bước “Bước đang chọn”") &&
            log.Text.Contains("(24, 42)") && !log.Text.Contains("Bước trước") && !File.Exists(Path.Combine(root, "inputs.txt")),
            "The check runs only the selected step and sends no input");
        repeats.Value = 1;
        string inputs = Path.Combine(root, "inputs.txt");
        runSelected.PerformClick();
        watch.Restart();
        while (stop.Enabled && watch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
        Check(!stop.Enabled && log.Text.Contains("Đang chạy lượt 1, bước 2/3 · Bước đang chọn · Click chuột trái tại (24, 42)") &&
            log.Text.Contains("Đang chạy lượt 1, bước 3/3 · B3 · Chờ 20 ms") &&
            !log.Text.Contains("Đang chạy lượt 1, bước 1/3") && File.ReadAllLines(inputs).Length == 1,
            "The run-selected button skips earlier steps and runs the selected step and its successors");
        log.Select(log.Text.IndexOf("Đang chạy lượt 1, bước 2/3", StringComparison.Ordinal), 12);
        Check(log.SelectionColor.ToArgb() == Color.FromArgb(20, 111, 66).ToArgb(),
            "Step progress in the journal is green");
        log.Select(log.Text.IndexOf("Đã chạy xong chuỗi nhiệm vụ.", StringComparison.Ordinal), 12);
        Check(log.SelectionColor.ToArgb() == log.ForeColor.ToArgb(), "Other journal entries keep their normal color");
        File.Delete(inputs);
        items.Clear();
        items.Add(new MissionStep { AutoName = true, Action = "key", KeyCode = 66 });
        for (int i = 1; i < 70; i++)
            items.Add(new MissionStep { AutoName = true, Action = "wait", Delay = i == 34 || i == 69 ? 1500 : 0 });
        refresh.Invoke(form, new object[] { 0 });
        ((Button)start).PerformClick();
        watch.Restart();
        while (!((string)steps.Rows[34].Cells[0].Value).StartsWith("▶ ") && watch.ElapsedMilliseconds < 5000)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Rectangle visibleTop = steps.GetRowDisplayRectangle(steps.FirstDisplayedScrollingRowIndex, false);
        Rectangle centered = steps.GetRowDisplayRectangle(34, false);
        Check((string)steps.Rows[34].Cells[0].Value == "▶ B35" &&
            Math.Abs(centered.Top + centered.Height / 2 - (visibleTop.Top + steps.ClientSize.Height) / 2) <= centered.Height,
            "The running step is centered in a long mission table");
        watch.Restart();
        while (!((string)steps.Rows[69].Cells[0].Value).StartsWith("▶ ") && watch.ElapsedMilliseconds < 5000)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        Check((string)steps.Rows[69].Cells[0].Value == "▶ B70" && steps.GetRowDisplayRectangle(69, false).Bottom <= steps.ClientSize.Height &&
            steps.FirstDisplayedScrollingRowIndex > 0 && steps.SelectedIndices[0] == 0 && (string)steps.Rows[68].Cells[0].Value == "B69",
            "The active step scrolls into view and is marked without changing the editor selection");
        Check(steps.Rows[69].DefaultCellStyle.BackColor == Color.FromArgb(20, 111, 66),
            "The running row applies the same highlight style to all its columns");
        watch.Restart();
        while (stop.Enabled && watch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
        Check(!stop.Enabled && (string)steps.Rows[69].Cells[0].Value == "B70", "The running-step marker clears when the mission finishes");
        File.Delete(inputs);
    }

    private static void VerifyLinkedJson(MainWindow form, Adb adb, string root)
    {
        string parent = Path.Combine(root, "parent-fixture.json");
        string first = Path.Combine(root, "first-fixture.json");
        string second = Path.Combine(root, "second-fixture.json");
        string inputs = Path.Combine(root, "inputs.txt");
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        Func<int, MissionStep> key = code => new MissionStep { Action = "key", AutoName = true, Name = "Phím", KeyCode = code };
        var a = new Mission { Version = 6, Repeats = 15, Timeout = 3, LoopMode = LoopMode.Manual,
            Steps = new List<MissionStep> { key(29), key(30) } };
        var b = new Mission { Version = 6, Repeats = 4, Timeout = 3,
            Steps = new List<MissionStep> { key(31) } };
        File.WriteAllText(first, MissionRunner.Json.Serialize(a));
        File.WriteAllText(second, MissionRunner.Json.Serialize(b));
        try
        {
            var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
            var rows = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
            items.AddRange(new[] { key(66), key(62) });
            window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
            MethodInfo insert = window.GetMethod("InsertJsonSteps", fields);
            int count = (int)insert.Invoke(form, new object[] { new[] { first, second }, false });
            Check(count == 3 && items.Select(step => step.KeyCode).SequenceEqual(new[] { 66, 29, 30, 31, 62 }) &&
                (string)rows.Rows[1].Cells[1].Value == "Bàn phím" && items[3].Name == "B4",
                "Inserting JSON steps copies editable rows in order after the selection and renumbers them");
            items[1].KeyCode = 19;
            Check(MissionRunner.LoadFile(first).Steps[0].KeyCode == 29, "Editing an inserted step leaves the source JSON intact");
            items.Clear();
            items.AddRange(new[] { key(66), key(62) });
            window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
            insert.Invoke(form, new object[] { new[] { first, second }, true });
            Check(items.Count == 4 && items[1].Action == "json" && items[2].Action == "json" &&
                (string)rows.Rows[1].Cells[1].Value == "Chạy JSON" && (string)rows.Rows[1].Cells[2].Value == Path.GetFileName(first) &&
                items[3].KeyCode == 62, "Linked files appear as one row each and insert after the selected step");
            var chain = (Mission)window.GetMethod("CurrentMission", fields).Invoke(form, null);
            string contents = MissionRunner.SerializeFile(chain, parent);
            Check(MissionRunner.Load(contents).Steps[1].JsonPath == Path.GetFileName(first) && chain.Steps[1].JsonPath == first,
                "Saving uses portable same-folder links and keeps the current editor paths");
            File.WriteAllText(parent, contents);
            var selected = new List<int>();
            chain = MissionRunner.LoadFile(parent);
            MissionRunner.CheckStep(null, null, chain.Steps[1], s => { }, CancellationToken.None);
            MissionRunner.Run(adb, Device, chain, s => { }, CancellationToken.None, 0, selected.Add);
            Func<int, string> sent = code => "-s " + Device + " shell input keyboard keyevent " + code;
            Check(File.ReadAllLines(inputs).SequenceEqual(new[] { sent(66), sent(29), sent(30), sent(31), sent(62) }) &&
                selected.SequenceEqual(new[] { 0, 1, 2, 3 }),
                "Linked JSON files run once in sequence and the progress marker tracks the outer rows");
            File.Delete(inputs);
            chain.Steps[1].Repeats = 2;
            MissionRunner.Run(adb, Device, chain, s => { }, CancellationToken.None);
            Check(File.ReadAllLines(inputs).SequenceEqual(new[] { sent(66), sent(29), sent(30), sent(29), sent(30), sent(31), sent(62) }),
                "Repeating a linked JSON row runs its complete child once per repeat");
            File.Delete(inputs);
            a.Steps = new List<MissionStep> { new MissionStep { Action = "json", Name = "Vòng", JsonPath = Path.GetFileName(parent) } };
            File.WriteAllText(first, MissionRunner.Json.Serialize(a));
            Expect<InvalidDataException>(() => MissionRunner.Run(adb, Device, chain, s => { }, CancellationToken.None));
            Check(!File.Exists(inputs), "Linked JSON cycles are rejected before any input");
            File.Delete(first);
            Expect<InvalidDataException>(() => MissionRunner.Run(adb, Device, chain, s => { }, CancellationToken.None));
            Check(!File.Exists(inputs), "A missing linked JSON is reported before input");
            MissionRunner.Run(adb, Device, chain, s => { }, CancellationToken.None, 2);
            Check(File.ReadAllLines(inputs).SequenceEqual(new[] { sent(31), sent(62) }),
                "Starting later skips links in the omitted part of a one-pass chain");
        }
        finally
        {
            File.Delete(inputs);
            File.Delete(parent);
            File.Delete(first);
            File.Delete(second);
        }
    }

    private static void VerifyMenus(MainWindow form)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        var menu = form.MainMenuStrip;
        Check(menu.Items.Cast<ToolStripItem>().Select(item => item.Text).SequenceEqual(new[] { "&Tệp", "&Chỉnh sửa", "&Hiển thị", "&Cài đặt", "Công cụ" }),
            "File, edit, view, settings and assistant menus are available");
        var aiMenu = ((ToolStripMenuItem)menu.Items[4]).DropDownItems;
        Check(aiMenu.Cast<ToolStripItem>().Select(item => item.Text)
            .SequenceEqual(new[] { "Nhật ký", "Trợ lý", "Lịch", "Nhập file AI", "AI hỗ trợ" }),
            "Tools groups the assisted game commands in a submenu");
        var support = (ToolStripMenuItem)aiMenu["aiSupport"];
        Check(support.DropDownItems.Cast<ToolStripItem>().Select(item => item.Name)
            .SequenceEqual(new[] { AiAgent.RuinsToolId, "heroes", "lineups", "fishing" }),
            "The AI tools submenu contains ruins, hero catalog, lineups and fishing");
        aiMenu["assistant"].PerformClick();
        var ai = (Form)window.GetField("aiPanel", fields).GetValue(form);
        Check(ai != null && ai.Visible && ai.AcceptButton != null, "AI opens its conversation panel");
        ai.Close();
        var file = (ToolStripMenuItem)menu.Items[0];
        var newMission = (ToolStripMenuItem)file.DropDownItems[0];
        var openMission = (ToolStripMenuItem)file.DropDownItems[1];
        var saveMission = file.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Lưu JSON");
        Check(newMission.Text == "Tạo JSON mới" && openMission.ShortcutKeys == (Keys.Control | Keys.O) &&
            saveMission.ShortcutKeys == (Keys.Control | Keys.S), "File menu exposes New, Open and Save");
        var insert = file.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "Chèn JSON");
        Check(insert.DropDownItems.Cast<ToolStripItem>().Select(item => item.Text).SequenceEqual(new[] {
            "Chèn file JSON", "Chèn các bước trong JSON" }), "File menu offers both JSON insertion modes");
        Check(!file.DropDownItems.OfType<ToolStripMenuItem>().Any(item => item.Text == "Sửa JSON" || item.Text == "Gộp JSON") &&
            !((ToolStripMenuItem)menu.Items[2]).DropDownItems.OfType<ToolStripMenuItem>().Any(item => item.Text == "Nút Gộp JSON"),
            "Edit JSON and Merge JSON are removed from the interface");
        var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
        var steps = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
        var copy = (ToolStripMenuItem)window.GetField("copyStepCommand", fields).GetValue(form);
        var paste = (ToolStripMenuItem)window.GetField("pasteStepCommand", fields).GetValue(form);
        Check(!copy.Enabled && !paste.Enabled, "Copy and paste start disabled without a step or copied data");
        items.Add(new MissionStep { Name = "B1", AutoName = true, Action = "key", KeyCode = 66 });
        window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
        copy.PerformClick();
        paste.PerformClick();
        Check(items.Count == 2 && items[1].Name == "B2" && items[1].KeyCode == 66 && !object.ReferenceEquals(items[0], items[1]),
            "Copy and paste duplicate a step below the selection with a new automatic name");
        var preview = (PictureBox)window.GetField("preview", fields).GetValue(form);
        var log = (RichTextBox)window.GetField("log", fields).GetValue(form);
        var view = (ToolStripMenuItem)menu.Items[2];
        var commandButtons = (List<Control>)window.GetField("stepEditBlocked", fields).GetValue(form);
        var openButton = commandButtons.Single(control => control.Text == "Mở JSON");
        var toolbar = ((Button)window.GetField("checkButton", fields).GetValue(form)).Parent;
        var saveButton = toolbar.Controls.OfType<Button>().Single(button => button.Text == "Lưu JSON");
        Check(!openButton.Visible && !saveButton.Visible && openMission.Enabled && saveMission.Enabled,
            "File commands stay enabled when desktop shortcuts are hidden");
        var viewOpen = (ToolStripMenuItem)view.DropDownItems.Cast<ToolStripItem>().Single(entry => entry.Text == "Nút Mở JSON");
        viewOpen.PerformClick();
        Check(openButton.Visible && !saveButton.Visible, "Each JSON shortcut can be shown independently");
        viewOpen.PerformClick();
        Check(!openButton.Visible, "The JSON shortcut can be hidden again");
        var stepButtonsView = view.DropDownItems.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "Nút chỉnh sửa bước");
        var stepEditTools = (Button[])window.GetField("stepEditTools", fields).GetValue(form);
        var stepOptions = stepButtonsView.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        Check(stepOptions.Select(option => option.Text).SequenceEqual(stepEditTools.Select(button => button.Text)),
            "View offers visibility settings for all five step edit buttons");
        for (int i = 0; i < stepOptions.Length; i++)
        {
            stepOptions[i].PerformClick();
            Check(!stepEditTools[i].Visible && stepEditTools.Where((button, index) => index != i).All(button => button.Visible),
                "Each edit button can be hidden independently");
            stepOptions[i].PerformClick();
        }
        int width = steps.Width;
        foreach (ToolStripItem entry in view.DropDownItems.Cast<ToolStripItem>().Take(3)) entry.PerformClick();
        form.PerformLayout();
        Check(!preview.Visible && !log.Visible && !steps.GridLines && steps.Width > width, "View menu hides optional panels and widens the steps table");
        foreach (ToolStripItem entry in view.DropDownItems.Cast<ToolStripItem>().Take(3)) entry.PerformClick();
        Check(preview.Visible && log.Visible && steps.GridLines, "View menu restores the panels and grid lines");

        var loaded = new Mission { Version = 6, Repeats = 5, Timeout = 10, RandomClick = true,
            DurationSeconds = 120, SourcePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "original.json"),
            Steps = items.ToList() };
        window.GetMethod("ApplyMission", fields).Invoke(form, new object[] { loaded });
        var toggle = (CheckBox)window.GetField("editPanelToggle", fields).GetValue(form);
        var actionOptions = (ComboBox)window.GetField("action", fields).GetValue(form);
        Check(!toggle.Checked && !actionOptions.Visible && steps.Visible && steps.Rows.Count == 2,
            "Opening an existing JSON defaults to view mode");
        var hasChanges = window.GetMethod("HasUnsavedMissionChanges", fields);
        items[0].Repeats = 2;
        Check((bool)hasChanges.Invoke(form, null), "New JSON detects edits to a loaded mission");
        items[0].Repeats = 1;
        Check(!(bool)hasChanges.Invoke(form, null), "An unchanged mission can be cleared without a prompt");
        newMission.PerformClick();
        var current = (Mission)window.GetMethod("CurrentMission", fields).Invoke(form, null);
        var stepName = (TextBox)window.GetField("stepName", fields).GetValue(form);
        Check(current.SourcePath == null && current.Steps.Count == 0 && steps.Rows.Count == 0 &&
            current.Repeats == 1 && current.Timeout == 20 && current.DurationSeconds == 60 && !current.RandomClick &&
            stepName.Text == "B1" && !form.Text.Contains("original.json") && !(bool)hasChanges.Invoke(form, null) &&
            toggle.Checked && actionOptions.Visible && actionOptions.Enabled,
            "New JSON clears the old rows and immediately opens the editor for the first step");

        string savePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "verify-direct-save.json");
        try
        {
            File.WriteAllText(savePath, MissionRunner.Json.Serialize(loaded));
            window.GetMethod("ApplyMission", fields).Invoke(form, new object[] { MissionRunner.LoadFile(savePath) });
            items[0].Repeats = 4;
            saveMission.PerformClick();
            Check(MissionRunner.LoadFile(savePath).Steps[0].Repeats == 4 &&
                !(bool)hasChanges.Invoke(form, null), "Saving writes straight to the open JSON");
            var draft = window.GetField("stepDraft", fields);
            var edit = window.GetMethod("BeginStepEdit", fields);
            edit.Invoke(form, null);
            stepName.Text = "Phím đã đổi";
            Check(saveMission.Enabled, "The JSON save command stays available during a step edit");
            saveMission.PerformClick();
            Check(MissionRunner.LoadFile(savePath).Steps[0].Name == "Phím đã đổi" && items[0].Name == "Phím đã đổi" &&
                draft.GetValue(form) == null && !(bool)hasChanges.Invoke(form, null),
                "Saving JSON commits the current step draft and persists it in one operation");

            edit.Invoke(form, null);
            var actions = (ComboBox)window.GetField("action", fields).GetValue(form);
            actions.SelectedIndex = 0;
            saveMission.PerformClick();
            Check(MissionRunner.LoadFile(savePath).Steps[0].Action == "key" && draft.GetValue(form) != null,
                "An invalid step draft stays open and does not overwrite the previous file");
            window.GetMethod("EndStepEdit", fields).Invoke(form, null);
        }
        finally { File.Delete(savePath); }
    }

    private static void VerifyStepClipboard(MainWindow form)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        var steps = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
        var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
        var copy = (ToolStripMenuItem)window.GetField("copyStepCommand", fields).GetValue(form);
        var replace = (ToolStripMenuItem)window.GetField("replaceStepsCommand", fields).GetValue(form);
        var paste = (ToolStripMenuItem)window.GetField("pasteStepCommand", fields).GetValue(form);
        MethodInfo refresh = window.GetMethod("RefreshSteps", fields);
        for (int i = 1; i <= 4; i++)
            items.Add(new MissionStep { Action = "wait", AutoName = true, Delay = i * 100 });
        refresh.Invoke(form, new object[] { 0 });
        steps.Rows[2].Selected = true;
        Check(steps.MultiSelect && !steps.AllowDrop && copy.Enabled && !replace.Enabled,
            "The mission table supports multi-selection without a drag mode");
        copy.PerformClick();

        refresh.Invoke(form, new object[] { 1 });
        replace.PerformClick();
        Check(items.Select(step => step.Delay).SequenceEqual(new[] { 100, 100, 300, 400 }) &&
            items[1].Name == "B2" && !ReferenceEquals(items[0], items[1]),
            "Paste over replaces consecutive target rows in table order without changing the number of steps");

        paste.PerformClick();
        Check(items.Select(step => step.Delay).SequenceEqual(new[] { 100, 100, 100, 300, 300, 400 }) &&
            items[2].Name == "B3" && items[3].Name == "B4" && !ReferenceEquals(items[1], items[2]),
            "Inserting copied rows places independent copies below the selection");

        refresh.Invoke(form, new object[] { items.Count - 1 });
        Check(!replace.Enabled && paste.Enabled, "Paste over requires enough existing rows from its target");
        window.GetMethod("ReplaceStepsAt", fields).Invoke(form, new object[] { items.Count - 1 });
        Check(items.Count == 6 && items[5].Delay == 400, "An out-of-range paste over leaves all rows intact");
    }

    private static void VerifyBulkWaitTimes(MainWindow form)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        var items = (List<MissionStep>)window.GetField("items", fields).GetValue(form);
        var steps = (MainWindow.StepGrid)window.GetField("steps", fields).GetValue(form);
        var command = (ToolStripMenuItem)window.GetField("changeWaitTimesCommand", fields).GetValue(form);
        MethodInfo apply = window.GetMethod("ApplyWaitTimes", fields);
        Check(!command.Enabled, "Batch wait editing is disabled without displayed waits");
        using (var sample = new Bitmap(40, 40))
            items.Add(new MissionStep { Name = "Câu cá", Action = "find", Width = 40, Height = 40, TemplateWidth = 25,
                TemplateHeight = 25, Template = ScreenTemplate.Capture(sample, new Rectangle(0, 0, 25, 25)),
                Delay = 120, MatchTimeoutSeconds = 10, ImagePostWait = 1500 });
        window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
        Check(command.Enabled, "Batch wait editing works in a chain with only a finding step and an integrated wait");
        items.AddRange(new[] {
            new MissionStep { Name = "Chờ 1", Action = "wait", Delay = 1000 },
            new MissionStep { Name = "Phím", Action = "key", KeyCode = 66, Delay = 450 },
            new MissionStep { Name = "Chuột", Action = "tap", Width = 40, Height = 40, MousePostWait = 1700 },
            new MissionStep { Name = "Phím không chờ", Action = "key", KeyCode = 66 }
        });
        window.GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
        steps.Rows[1].Selected = true;
        Check(command.Enabled && (int)apply.Invoke(form, new object[] { true, 2500 }) == 2 &&
            items[0].ImagePostWait == 2500 && items[1].Delay == 2500 && items[3].MousePostWait == 1700 &&
            steps.SelectedIndices.SequenceEqual(new[] { 0, 1 }) && (string)steps.Rows[0].Cells[3].Value == "2500 ms",
            "Batch editing changes only displayed waits on selected rows and keeps the selection");
        int changed = (int)apply.Invoke(form, new object[] { false, 1000 });
        var mission = (Mission)window.GetMethod("CurrentMission", fields).Invoke(form, null);
        mission = MissionRunner.Load(MissionRunner.Json.Serialize(mission));
        Check(changed == 4 && mission.Steps.Select(step => step.Delay).SequenceEqual(new[] { 120, 1000, 1000, 0, 0 }) &&
            mission.Steps[0].ImagePostWait == 1000 && mission.Steps[0].MatchTimeoutSeconds == 10 && mission.Steps[3].MousePostWait == 1000 &&
            (string)steps.Rows[3].Cells[3].Value == "1000 ms" && (string)steps.Rows[4].Cells[3].Value == "",
            "Batch editing all displayed waits preserves image lookup timeouts, repeat intervals and rows without waits");
    }

    private static void VerifyStepShortcuts(MainWindow form, string root)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags stat = BindingFlags.Static | BindingFlags.NonPublic;
        Type window = typeof(MainWindow);
        var buttons = (Button[])window.GetField("stepTools", instance).GetValue(form);
        Check(buttons.Select(button => button.AccessibleName).SequenceEqual(new[] {
            "Tạo bước tìm ảnh", "Thêm bước chờ", "Tạo bước click chuột trái", "Tạo bước click chuột phải", "Tạo bước bàn phím",
            "Tạo bước lăn chuột giữa", "Tạo bước kéo / vuốt"
        }) && buttons.Select(button => button.Top).SequenceEqual(buttons.Select(button => button.Top).OrderBy(top => top).Distinct()),
            "The vertical tools keep their order and add a hand icon for dragging");
        var actions = (ComboBox)window.GetField("action", instance).GetValue(form);
        var items = (List<MissionStep>)window.GetField("items", instance).GetValue(form);
        var hotkey = window.GetMethod("ProcessCmdKey", instance);
        Func<Keys, bool> press = keys => (bool)hotkey.Invoke(form, new object[] { new Message(), keys });
        Check(press(Keys.Alt | Keys.D1) && actions.Text == "Tìm điểm ảnh rồi click" &&
            press(Keys.Alt | Keys.D2) && items.Count == 1 && items[0].Action == "wait" &&
            press(Keys.Alt | Keys.D3) && actions.Text == "Click chuột trái" &&
            press(Keys.Alt | Keys.D4) && actions.Text == "Click chuột phải" &&
            press(Keys.Alt | Keys.D5) && actions.Text == "Bàn phím", "Alt+1 to Alt+5 route to the corresponding step tools");
        buttons[5].PerformClick();
        var wheelDirection = (ComboBox)window.GetField("wheelDirection", instance).GetValue(form);
        var wheelMethod = (ComboBox)window.GetField("wheelMethod", instance).GetValue(form);
        var wheelNotches = (NumericUpDown)window.GetField("wheelNotches", instance).GetValue(form);
        Check(actions.Text == "Lăn chuột giữa" && wheelDirection.Visible && wheelDirection.SelectedIndex == 1 &&
            wheelNotches.Value == 1 && wheelMethod.SelectedIndex == 0,
            "The mouse wheel tool defaults to a one-notch downward touch swipe");
        wheelDirection.SelectedIndex = 0;
        wheelNotches.Value = 4;
        window.GetMethod("AddStep", instance).Invoke(form, null);
        var stepTable = (MainWindow.StepGrid)window.GetField("steps", instance).GetValue(form);
        var waitToggle = (CheckBox)window.GetField("postWaitEnabled", instance).GetValue(form);
        var waitMs = (NumericUpDown)window.GetField("postWait", instance).GetValue(form);
        Check(items.Count == 2 && items[1].Action == "scroll" && items[1].WheelNotches == 4 && items[1].Width == 0 &&
            items[1].MousePostWait == 1000 && (string)stepTable.Rows[1].Cells[3].Value == "1000 ms" &&
            waitToggle.Visible && waitToggle.Checked && !waitToggle.Enabled,
            "The editor adds a mouse wheel step with a 1000 ms wait on the same row");
        window.GetMethod("BeginStepEdit", instance).Invoke(form, null);
        waitMs.Value = 1350;
        Check(waitToggle.Checked && items[1].MousePostWait == 1000 && (string)stepTable.Rows[1].Cells[3].Value == "1000 ms",
            "Changing the mouse wait leaves the saved row intact until the edit is saved");
        window.GetMethod("SaveStepEdit", instance).Invoke(form, null);
        Check(items[1].MousePostWait == 1350 && (string)stepTable.Rows[1].Cells[3].Value == "1350 ms",
            "Saving the edited mouse wait refreshes the row");
        window.GetMethod("BeginStepEdit", instance).Invoke(form, null);
        waitToggle.Checked = false;
        window.GetMethod("SaveStepEdit", instance).Invoke(form, null);
        Check(items[1].MousePostWait == 0 && ((string)stepTable.Rows[1].Cells[3].Value).Length == 0,
            "The mouse wait can be turned off independently");
        Keys dragShortcut = Keys.Control | Keys.Shift | Keys.Alt | Keys.NumPad7;
        var custom = new[] { Keys.F2, Keys.None, Keys.None, Keys.None, Keys.None, Keys.None, dragShortcut,
            Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F11 };
        var duplicate = (Keys[])custom.Clone();
        duplicate[1] = Keys.F2;
        MethodInfo validate = window.GetMethod("ValidStepShortcuts", stat);
        Check((bool)validate.Invoke(null, new object[] { custom }) &&
            !(bool)validate.Invoke(null, new object[] { duplicate }),
            "Disabled shortcuts may repeat and a duplicate active shortcut is rejected");
        try
        {
            File.WriteAllText(Path.Combine(root, "MiniHero.shortcuts.json"),
                MissionRunner.Json.Serialize(custom.Take(5).Select(key => (int)key).ToArray()));
            Check(((Keys[])window.GetMethod("ReadStepShortcuts", stat).Invoke(null, null))
                .SequenceEqual(new[] { Keys.F2 }.Concat(Enumerable.Repeat(Keys.None, 11))),
                "Old five-key settings keep their shortcuts with the new shortcuts unassigned");
            File.WriteAllText(Path.Combine(root, "MiniHero.shortcuts.json"),
                MissionRunner.Json.Serialize(custom.Where((key, index) => index != 6).Select(key => (int)key).ToArray()));
            var migrated = (Keys[])window.GetMethod("ReadStepShortcuts", stat).Invoke(null, null);
            Check(migrated[6] == Keys.None && migrated.Skip(7).SequenceEqual(custom.Skip(7)),
                "Existing edit shortcuts keep their actions when the hand shortcut is added");
            var dialog = (Form)window.GetField("settingsDialog", instance).GetValue(form);
            dialog.Show(form);
            var tabs = dialog.Controls.OfType<TabControl>().Single();
            Check(tabs.TabPages.Cast<TabPage>().Select(page => page.Text).SequenceEqual(new[] { "Chạy nhiệm vụ", "Thêm bước", "Phím tắt", "Giao diện" }),
                "Settings groups runtime, step creation, and shortcuts into separate tabs");
            tabs.SelectedIndex = 2;
            var boxes = tabs.SelectedTab.Controls[0].Controls.OfType<TextBox>().ToArray();
            MethodInfo capture = boxes[0].GetType().GetMethod("ProcessCmdKey", instance);
            capture.Invoke(boxes[0], new object[] { new Message(), Keys.OemQuestion });
            capture.Invoke(boxes[1], new object[] { new Message(), Keys.Delete });
            capture.Invoke(boxes[2], new object[] { new Message(), Keys.Escape });
            capture.Invoke(boxes[3], new object[] { new Message(), Keys.Control | Keys.ControlKey });
            boxes[3].GetType().GetMethod("OnKeyUp", instance).Invoke(boxes[3], new object[] { new KeyEventArgs(Keys.ControlKey) });
            capture.Invoke(boxes[6], new object[] { new Message(), dragShortcut });
            Check(boxes.Length == 12 && boxes[0].Text.Length > 0 && boxes[1].Text == "Delete" && boxes[2].Text == "Esc" &&
                boxes[3].Text == "Ctrl" && boxes[6].Text == "Ctrl+Shift+Alt+NumPad7" &&
                boxes.Skip(7).Select(box => box.AccessibleName).SequenceEqual(new[] { "Bước mới", "Sửa bước", "Lên", "Xuống", "Xóa bước" }),
                "The shortcut editor captures punctuation, Delete, Escape, modifiers and combined numpad keys");
            var clear = tabs.SelectedTab.Controls[0].Controls.OfType<Button>().Single(button => button.AccessibleName == "Bỏ gán phím Chờ");
            clear.PerformClick();
            Check(boxes[1].Text == "Không dùng", "The clear button unassigns a shortcut without reserving a keyboard key");
            ((Button)dialog.AcceptButton).PerformClick();
            var fromTab = (Keys[])window.GetMethod("ReadStepShortcuts", stat).Invoke(null, null);
            Check(fromTab[0] == Keys.OemQuestion && fromTab[1] == Keys.None && fromTab[6] == dragShortcut,
                "Confirming Settings saves the shortcuts captured on the tab");
            dialog.Hide();
            window.GetMethod("SaveStepShortcuts", instance).Invoke(form, new object[] { custom });
            var saved = (Keys[])window.GetMethod("ReadStepShortcuts", stat).Invoke(null, null);
            Check(saved.SequenceEqual(custom) && press(Keys.F2) && actions.Text == "Tìm điểm ảnh rồi click",
                "A remapped shortcut takes effect and is saved beside the app");
            buttons[6].PerformClick();
            Check(actions.Text == "Kéo / Vuốt" && buttons[6].Image != null &&
                press(Keys.F2) && press(dragShortcut) && actions.Text == "Kéo / Vuốt",
                "The hand icon and its assigned shortcut both open the drag editor");

            var toggle = (CheckBox)window.GetField("editPanelToggle", instance).GetValue(form);
            var editTools = (Button[])window.GetField("stepEditTools", instance).GetValue(form);
            var draft = window.GetField("stepDraft", instance);
            window.GetMethod("RefreshSteps", instance).Invoke(form, new object[] { 1 });
            foreach (Button tool in editTools) tool.Visible = false;
            toggle.Checked = false;
            Check(press(Keys.F7) && toggle.Checked && draft.GetValue(form) != null, "A hidden edit button can still run from its shortcut");
            window.GetMethod("EndStepEdit", instance).Invoke(form, null);
            MissionStep moved = items[1];
            Check(press(Keys.F8) && ReferenceEquals(items[0], moved) && press(Keys.F9) && ReferenceEquals(items[1], moved),
                "The up and down shortcuts move the selected step even when their buttons are hidden");
            Check(press(Keys.F11) && !items.Contains(moved) && press(Keys.F6) &&
                (bool)window.GetField("composingStep", instance).GetValue(form),
                "The hidden delete and new-step buttons can still run from their shortcuts");
        }
        finally { File.Delete(Path.Combine(root, "MiniHero.shortcuts.json")); }
    }

    private static void VerifyImageNameEditor(MainWindow form)
    {
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var items = (List<MissionStep>)typeof(MainWindow).GetField("items", fields).GetValue(form);
        var steps = (MainWindow.StepGrid)typeof(MainWindow).GetField("steps", fields).GetValue(form);
        var name = (TextBox)typeof(MainWindow).GetField("imageName", fields).GetValue(form);
        var ink = (ComboBox)typeof(MainWindow).GetField("imageNameColor", fields).GetValue(form);
        var ocr = (CheckBox)typeof(MainWindow).GetField("recognizeText", fields).GetValue(form);
        var phrase = (TextBox)typeof(MainWindow).GetField("textToFind", fields).GetValue(form);
        MethodInfo editStep = typeof(MainWindow).GetMethod("BeginStepEdit", fields);
        MethodInfo saveStep = typeof(MainWindow).GetMethod("SaveStepEdit", fields);
        var matchPercent = (NumericUpDown)typeof(MainWindow).GetField("matchPercent", fields).GetValue(form);
        var matchTimeout = (NumericUpDown)typeof(MainWindow).GetField("matchTimeout", fields).GetValue(form);
        var stepRepeats = (NumericUpDown)typeof(MainWindow).GetField("stepRepeats", fields).GetValue(form);
        var stepRepeatMode = (ComboBox)typeof(MainWindow).GetField("stepRepeatMode", fields).GetValue(form);
        var repeatTimeout = (NumericUpDown)typeof(MainWindow).GetField("repeatTimeout", fields).GetValue(form);
        var nextRepeatImage = (Label)typeof(MainWindow).GetField("nextRepeatImage", fields).GetValue(form);
        var action = (ComboBox)typeof(MainWindow).GetField("action", fields).GetValue(form);
        var legacyAction = (Label)typeof(MainWindow).GetField("legacyAction", fields).GetValue(form);
        var skipMissing = (CheckBox)typeof(MainWindow).GetField("skipMissing", fields).GetValue(form);
        var animatedImage = (CheckBox)typeof(MainWindow).GetField("animatedImage", fields).GetValue(form);
        var autoWait = (CheckBox)typeof(MainWindow).GetField("autoWait", fields).GetValue(form);
        var addWait = (Button)typeof(MainWindow).GetField("addWaitButton", fields).GetValue(form);
        var newStep = (Button)typeof(MainWindow).GetField("newStepButton", fields).GetValue(form);
        var stepName = (TextBox)typeof(MainWindow).GetField("stepName", fields).GetValue(form);
        Check(!action.Visible && newStep.Enabled, "The empty editor hides action fields until a step is created");
        Check(action.Items.Cast<string>().SequenceEqual(new[] { "Click chuột trái", "Tìm điểm ảnh rồi click", "Click chuột phải", "Bàn phím", "Lăn chuột giữa", "Kéo / Vuốt",
            "AI" }) && addWait.Visible,
            "The action editor offers separate mouse buttons and a keyboard option, with Wait as a separate button");
        var aiMode = (ComboBox)typeof(MainWindow).GetField("aiMode", fields).GetValue(form);
        var displayAction = typeof(MainWindow).GetMethod("DisplayEditorAction", fields);
        var editorAction = typeof(MainWindow).GetProperty("EditorAction", fields);
        displayAction.Invoke(form, new object[] { BeachExplorer.Action });
        Check((string)action.SelectedItem == "AI" && (string)aiMode.SelectedItem == "Khám phá Di Tích Viễn Cổ" &&
            (string)editorAction.GetValue(form, null) == BeachExplorer.Action, "Existing Beach steps open under AI and keep the Beach action");
        displayAction.Invoke(form, new object[] { AiVision.Action });
        Check((string)action.SelectedItem == "AI" && (string)aiMode.SelectedItem == "Quan sát PVP" &&
            (string)editorAction.GetValue(form, null) == AiVision.Action, "Existing PVP steps open under AI and keep the PVP action");
        displayAction.Invoke(form, new object[] { "tap" });
        Check(!matchPercent.Visible && !skipMissing.Visible && !matchTimeout.Visible, "Fixed click hides image options");
        var image = new Bitmap(40, 40);
        items.Add(new MissionStep { Name = "Bước tìm nút", Action = "find", Delay = 800, Width = 40, Height = 40,
            TemplateWidth = 25, TemplateHeight = 25, Template = ScreenTemplate.Capture(image, new Rectangle(0, 0, 25, 25)) });
        items.Add(new MissionStep { Name = "Chờ màn hình", Action = "wait", Delay = 800 });
        typeof(MainWindow).GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 0 });
        var viewedName = (TextBox)typeof(MainWindow).GetField("viewedStepName", fields).GetValue(form);
        Check(action.Visible && matchPercent.Visible && name.Visible && stepRepeats.Visible &&
            !action.Enabled && !matchPercent.Enabled && !name.Enabled && !stepRepeats.Enabled &&
            viewedName.ReadOnly && viewedName.Text == "Bước tìm nút",
            "Selecting a saved row shows read-only details in the editing panel");
        editStep.Invoke(form, null);
        Check(ink.Enabled && ink.SelectedIndex == (int)ImageNameInk.Black &&
            ink.Items.Cast<string>().SequenceEqual(new[] { "Đen", "Đỏ", "Xanh", "Vàng" }),
            "The image name color defaults to black and offers all four choices");
        ink.SelectedIndex = (int)ImageNameInk.Red;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", fields).Invoke(ink, new object[] { EventArgs.Empty });
        Check(name.ForeColor == Color.Firebrick && items[0].ImageNameColor == ImageNameInk.Black,
            "The image name color can preview without committing the draft");
        Check(stepRepeats.Visible && stepRepeats.Value == 1, "An existing step opens with one repeat");
        stepRepeats.Value = 3;
        Check(action.SelectedIndex == 1 && matchPercent.Visible && skipMissing.Visible && matchPercent.Minimum == 70 &&
            matchPercent.Maximum == 100 && matchPercent.Value == 90, "Selecting a find step automatically selects its action and shows its cutoff");
        var toggleSkip = typeof(CheckBox).GetMethod("OnClick", fields);
        Check(ocr.Visible && !ocr.Checked && !phrase.Enabled, "New and legacy image steps start with OCR off");
        toggleSkip.Invoke(ocr, new object[] { EventArgs.Empty });
        phrase.Text = "Chúc mừng nhận";
        Check(phrase.Enabled && !items[0].RecognizeText, "OCR entry updates only the draft until saved");
        toggleSkip.Invoke(skipMissing, new object[] { EventArgs.Empty });
        Check(skipMissing.Checked && !items[0].SkipIfImageMissing, "Checking skip changes only the draft");
        toggleSkip.Invoke(skipMissing, new object[] { EventArgs.Empty });
        Check(!items[0].SkipIfImageMissing, "Unchecking skip makes the selected image required");
        name.Text = "  Nút nhận thưởng  ";
        matchPercent.Value = 95;
        Check(matchTimeout.Visible && matchTimeout.Value == 5, "An existing image step shows the five-second default");
        matchTimeout.Value = 12;
        saveStep.Invoke(form, null);
        Check(items[0].ImageName == "Nút nhận thưởng" && (string)steps.Rows[0].Cells[2].Value == "Nút nhận thưởng",
            "Saving the name updates the selected image step and list");
        var inkMission = new Mission { Version = 5, Repeats = 1, Timeout = 20, Steps = new List<MissionStep> { items[0] } };
        var restoredOcrStep = MissionRunner.Load(MissionRunner.Json.Serialize(inkMission)).Steps[0];
        Check(restoredOcrStep.RecognizeText && restoredOcrStep.TextToFind == "Chúc mừng nhận" &&
            ocr.Visible && ocr.Checked && !ocr.Enabled && !phrase.Enabled,
            "Saved OCR settings round-trip with JSON and appear read-only on selection");
        Check(ocr.Text == "Khớp ảnh hoặc chữ", "The image-or-text editor label describes the saved OCR behavior");
        Check(steps.Rows[0].Cells[2].Style.ForeColor == Color.Firebrick &&
            MissionRunner.Load(MissionRunner.Json.Serialize(inkMission)).Steps[0].ImageNameColor == ImageNameInk.Red,
            "The image name color is painted in the table and retained in JSON");
        var journal = (RichTextBox)typeof(MainWindow).GetField("log", fields).GetValue(form);
        var logProgress = typeof(MainWindow).GetMethod("Log", fields, null, new[] { typeof(string), typeof(MissionStep) }, null);
        var recordedLines = new List<string>();
        using (var token = new CancellationTokenSource())
        {
            // Stop before attempting any input so this exercise uses the real progress callback without needing ADB.
            Expect<OperationCanceledException>(() => MissionRunner.Run(null, null, inkMission, recordedLines.Add, token.Token,
                logProgress: (message, step) => {
                    logProgress.Invoke(form, new object[] { message, step });
                    token.Cancel();
                }));
        }
        int titleStart = journal.Text.LastIndexOf("Đang chạy lượt", StringComparison.Ordinal);
        int nameStart = journal.Text.LastIndexOf("Nút nhận thưởng", StringComparison.Ordinal);
        Check(titleStart >= 0 && nameStart > titleStart, "Running an image step logs its name in the progress line");
        journal.Select(titleStart, "Đang chạy lượt".Length);
        Check(journal.SelectionColor.ToArgb() == Color.FromArgb(20, 111, 66).ToArgb(),
            "The image progress heading stays green");
        journal.Select(nameStart, items[0].ImageName.Length);
        Check(journal.SelectionColor.ToArgb() == steps.Rows[0].Cells[2].Style.ForeColor.ToArgb(),
            "The journal image name uses the same ink as its step row");
        typeof(MainWindow).GetMethod("ShowRunningStep", fields).Invoke(form, new object[] { 0 });
        Check(steps.Rows[0].DefaultCellStyle.BackColor == Color.FromArgb(20, 111, 66),
            "The running image cell uses the same highlight as the rest of its row");
        typeof(MainWindow).GetMethod("ShowRunningStep", fields).Invoke(form, new object[] { -1 });
        Check(steps.Rows[0].Cells[2].Style.ForeColor == Color.Firebrick,
            "The image ink is restored when the step stops running");
        steps.ClearSelection();
        steps.Rows[1].Selected = true;
        Check(stepRepeats.Value == 1 && items[0].Repeats == 3, "Changing a selected step's repeats does not affect other steps");
        var waitDelay = (NumericUpDown)typeof(MainWindow).GetField("delay", fields).GetValue(form);
        Check(!name.Visible && !matchPercent.Visible && !matchTimeout.Visible && legacyAction.Visible &&
            legacyAction.Text == "Chờ" && viewedName.Text == "Chờ màn hình" && waitDelay.Visible &&
            waitDelay.Value == 800 && !waitDelay.Enabled,
            "Selecting a wait row shows its own read-only options instead of image options");
        steps.ClearSelection();
        steps.Rows[0].Selected = true;
        Check(viewedName.Text == "Bước tìm nút" && name.Text == "Nút nhận thưởng" &&
            matchPercent.Value == 95 && matchTimeout.Value == 12 && stepRepeats.Value == 3 &&
            !matchTimeout.Enabled && !stepRepeats.Enabled,
            "Selecting another row updates the displayed values without enabling editing");
        editStep.Invoke(form, null);
        Check(action.SelectedIndex == 1 && name.Text == "Nút nhận thưởng" && matchPercent.Value == 95 && items[0].MatchPercent == 95,
            "Reopening the image editor restores its name and cutoff");
        Check(matchTimeout.Value == 12, "Reselecting an image step restores its own timeout");
        typeof(MainWindow).GetMethod("EndStepEdit", fields).Invoke(form, null);
        newStep.PerformClick();
        Check(stepRepeats.Value == 1, "A new step gets the one-repeat default");
        stepRepeats.Value = 2;
        Check(steps.SelectedIndices.Length == 0 && matchPercent.Value == 90 && items[0].MatchPercent == 95 &&
            skipMissing.Visible && skipMissing.Checked && !animatedImage.Checked,
            "A new image step defaults to 90%, skipping missing images, and animated matching off");
        matchPercent.Value = 92;
        Check(matchTimeout.Value == 10, "A new image step defaults to ten seconds");
        matchTimeout.Value = 7;
        toggleSkip.Invoke(skipMissing, new object[] { EventArgs.Empty });
        typeof(MainWindow).GetMethod("ReplacePreview", fields).Invoke(form, new object[] { image, "emulator-5554" });
        typeof(MainWindow).GetField("templateArea", fields).SetValue(form, new Rectangle(0, 0, 25, 25));
        stepName.Text = "B3";
        typeof(MainWindow).GetMethod("AddStep", fields).Invoke(form, null);
        var waitEnabled = (CheckBox)typeof(MainWindow).GetField("postWaitEnabled", fields).GetValue(form);
        var waitAmount = (NumericUpDown)typeof(MainWindow).GetField("postWait", fields).GetValue(form);
        Check(items.Count == 3 && items[2].Repeats == 2 && items[2].ImagePostWait == 1500 && items[2].Delay == 0 &&
            items[2].ImageNameColor == ImageNameInk.Black &&
            (string)steps.Rows[2].Cells[3].Value == "1500 ms" && waitEnabled.Visible && !waitEnabled.Enabled && stepName.Text == "B4",
            "The default 1500 ms image wait is visible on the image row without adding a wait row");
        editStep.Invoke(form, null);
        Check(items[2].MatchPercent == 92 && items[0].MatchPercent == 95 && matchPercent.Value == 92,
            "The same cutoff field saves a new image threshold and then displays the selected step's threshold");
        Check(items[2].MatchTimeoutSeconds == 7 && items[0].MatchTimeoutSeconds == 12 && matchTimeout.Value == 7,
            "Adding an image step keeps its timeout independent of other steps");
        waitAmount.Value = 2200;
        Check(items[2].ImagePostWait == 1500 && items[0].ImagePostWait == 0,
            "An edited image wait stays in the draft before saving");
        waitEnabled.Checked = false;
        Check(items[2].ImagePostWait == 1500 && !waitAmount.Enabled, "The draft image wait can be disabled");
        waitEnabled.Checked = true;
        saveStep.Invoke(form, null);
        addWait.PerformClick();
        var pair = new Mission { Version = 5, Repeats = 1, Timeout = 20, Steps = items.Skip(2).Take(2).ToList() };
        Mission savedPair = MissionRunner.Load(MissionRunner.Json.Serialize(pair));
        Check(savedPair.Steps[0].MatchTimeoutSeconds == 7 && !savedPair.Steps[0].SkipIfImageMissing &&
            savedPair.Steps[0].ImagePostWait == 2200 && savedPair.Steps[1].Action == "wait" && savedPair.Steps[1].Delay == 1000,
            "Image wait settings and separate 1000 ms wait rows persist independently");
        typeof(MainWindow).GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 2 });
        autoWait.Checked = false;
        var bounds = (Rectangle)typeof(MainWindow).GetMethod("ImageBounds", fields).Invoke(form, null);
        var beginCapture = typeof(MainWindow).GetMethod("BeginPreviewDrag", fields);
        var mouse = new MouseEventArgs(MouseButtons.Left, 1, bounds.Left + 4, bounds.Top + 4, 0);
        beginCapture.Invoke(form, new object[] { null, mouse });
        Check(steps.SelectedIndices.Length == 1 && !matchPercent.Enabled, "Preview clicks do not start editing a saved row");
        newStep.PerformClick();
        typeof(MainWindow).GetMethod("BeginPreviewDrag", fields).Invoke(form, new object[] { null,
            new MouseEventArgs(MouseButtons.Left, 1, bounds.Left + 4, bounds.Top + 4, 0) });
        Check(steps.SelectedIndices.Length == 0 && matchPercent.Value == 90 && items[2].MatchPercent == 92,
            "Selecting a fresh image automatically starts a new step at the 90% default");
        typeof(MainWindow).GetField("templateArea", fields).SetValue(form, new Rectangle(0, 0, 25, 25));
        typeof(MainWindow).GetMethod("AddStep", fields).Invoke(form, null);
        Check(items.Count == 5 && items[4].Action == "find" && items[4].Delay == 0 && items[4].ImagePostWait == 1500 && items[4].MatchPercent == 90 &&
            items[4].MatchTimeoutSeconds == 10 && items[4].SkipIfImageMissing && !items[4].AnimatedImage,
            "Adding the next image step restores all defaults and stores them in the step");
        addWait.PerformClick();
        Check(items.Count == 6 && items[5].Action == "wait" && items[5].Delay == 1000, "Explicit Wait still adds one Wait step when auto wait is off");
        autoWait.Checked = true;
        items.Add(new MissionStep { Name = "Click", Action = "tap", X = 10, Y = 10, Width = 40, Height = 40 });
        typeof(MainWindow).GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 6 });
        Check(action.SelectedIndex == 0 && action.Visible && !action.Enabled && !matchPercent.Visible && !skipMissing.Visible,
            "Selecting a fixed click shows its action and hides image-only fields");
        steps.ClearSelection();
        steps.Rows[2].Selected = true;
        editStep.Invoke(form, null);
        var changeRepeatMode = typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", fields);
        stepRepeatMode.SelectedIndex = (int)StepRepeatMode.UntilNextImage;
        changeRepeatMode.Invoke(stepRepeatMode, new object[] { EventArgs.Empty });
        Check(!stepRepeats.Visible && repeatTimeout.Visible && repeatTimeout.Enabled && repeatTimeout.Value == 60 &&
            nextRepeatImage.Visible && nextRepeatImage.Text == "B5" &&
            items[2].RepeatMode == StepRepeatMode.Count, "Image repeat mode changes only the draft and shows the next image step");
        repeatTimeout.Value = 12;
        stepRepeatMode.SelectedIndex = (int)StepRepeatMode.Count;
        changeRepeatMode.Invoke(stepRepeatMode, new object[] { EventArgs.Empty });
        Check(stepRepeats.Visible && stepRepeats.Value == 2 && !nextRepeatImage.Visible && !repeatTimeout.Visible,
            "Count mode restores its own count and hides the image condition");
        stepRepeatMode.SelectedIndex = (int)StepRepeatMode.UntilNextImage;
        changeRepeatMode.Invoke(stepRepeatMode, new object[] { EventArgs.Empty });
        saveStep.Invoke(form, null);
        var repeatMission = new Mission { Version = 6, Repeats = 1, Timeout = 20, Steps = items };
        Check(items[2].RepeatTimeoutSeconds == 12 &&
            MissionRunner.Load(MissionRunner.Json.Serialize(repeatMission)).Steps[2].RepeatTimeoutSeconds == 12,
            "The repeat deadline is edited per step and saved to JSON");
        typeof(MainWindow).GetMethod("EndStepEdit", fields).Invoke(form, null);
        var autoImageWait = (CheckBox)typeof(MainWindow).GetField("autoImageWait", fields).GetValue(form);
        autoImageWait.Checked = false;
        newStep.PerformClick();
        Check(!waitEnabled.Checked, "Unchecking the image wait setting applies to new image steps");
        typeof(MainWindow).GetField("templateArea", fields).SetValue(form, new Rectangle(0, 0, 25, 25));
        typeof(MainWindow).GetMethod("AddStep", fields).Invoke(form, null);
        Check(items.Count == 8 && items[7].Action == "find" && items[7].ImagePostWait == 0,
            "The shared auto wait does not add a delay or row when image waiting is off");
    }

    private static void VerifyAutoStepNames(MainWindow form)
    {
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var items = (List<MissionStep>)typeof(MainWindow).GetField("items", fields).GetValue(form);
        var name = (TextBox)typeof(MainWindow).GetField("stepName", fields).GetValue(form);
        var steps = (MainWindow.StepGrid)typeof(MainWindow).GetField("steps", fields).GetValue(form);
        MethodInfo add = typeof(MainWindow).GetMethod("AddWaitStep", fields);
        MethodInfo remove = typeof(MainWindow).GetMethod("RemoveStep", fields);
        MethodInfo move = typeof(MainWindow).GetMethod("MoveStep", fields);
        Check(name.Text == "B1", "The step editor starts with an automatically filled B1");
        add.Invoke(form, null);
        Check(items[0].Name == "B1" && items[0].AutoName && name.Text == "B2", "Adding a step advances the default name");
        name.Text = "Chờ xong trận";
        add.Invoke(form, null);
        name.Clear();
        add.Invoke(form, null);
        move.Invoke(form, new object[] { -1 });
        steps.ClearSelection();
        steps.Rows[0].Selected = true;
        remove.Invoke(form, null);
        Check(items[0].Name == "B1" && items[0].AutoName && items[1].Name == "Chờ xong trận" && !items[1].AutoName && name.Text == "B3",
            "Moving and deleting steps renumbers automatic names while keeping custom names");
        var mission = (Mission)typeof(MainWindow).GetMethod("CurrentMission", fields).Invoke(form, null);
        Check(MissionRunner.Load(MissionRunner.Json.Serialize(mission)).Steps[0].AutoName, "Automatic names survive a JSON round-trip");
    }

    private static void VerifyStepEditing(MainWindow form)
    {
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var items = (List<MissionStep>)typeof(MainWindow).GetField("items", fields).GetValue(form);
        var steps = (MainWindow.StepGrid)typeof(MainWindow).GetField("steps", fields).GetValue(form);
        var name = (TextBox)typeof(MainWindow).GetField("stepName", fields).GetValue(form);
        var delay = (NumericUpDown)typeof(MainWindow).GetField("delay", fields).GetValue(form);
        var imageName = (TextBox)typeof(MainWindow).GetField("imageName", fields).GetValue(form);
        var match = (NumericUpDown)typeof(MainWindow).GetField("matchPercent", fields).GetValue(form);
        var matchTimeout = (NumericUpDown)typeof(MainWindow).GetField("matchTimeout", fields).GetValue(form);
        MethodInfo add = typeof(MainWindow).GetMethod("AddWaitStep", fields);
        MethodInfo edit = typeof(MainWindow).GetMethod("BeginStepEdit", fields);
        MethodInfo save = typeof(MainWindow).GetMethod("SaveStepEdit", fields);
        MethodInfo cancel = typeof(MainWindow).GetMethod("EndStepEdit", fields);

        add.Invoke(form, null);
        edit.Invoke(form, null);
        delay.Value = 1250;
        form.Size = form.MinimumSize;
        Application.DoEvents();
        var saveStep = (Button)typeof(MainWindow).GetField("saveStepButton", fields).GetValue(form);
        var cancelStep = (Button)typeof(MainWindow).GetField("cancelEditButton", fields).GetValue(form);
        Rectangle saveBounds = saveStep.RectangleToScreen(saveStep.ClientRectangle);
        Check(saveStep.Visible && cancelStep.Visible && saveStep.Text == "Lưu bước" &&
            saveBounds.Top >= steps.RectangleToScreen(steps.ClientRectangle).Bottom &&
            saveBounds.Bottom <= delay.RectangleToScreen(delay.ClientRectangle).Top,
            "Save and Cancel are immediately below the table even in a small window");
        save.Invoke(form, null);
        Check(items.Count == 1 && items[0].Action == "wait" && items[0].Delay == 1250,
            "A step can be edited before the mission has ever been saved");

        var image = new Bitmap(40, 40);
        using (Graphics graphics = Graphics.FromImage(image)) graphics.Clear(Color.CornflowerBlue);
        string template = ScreenTemplate.Capture(image, new Rectangle(0, 0, 16, 16));
        var original = new MissionStep { Name = "Tìm nút", Action = "find", Delay = 500, Width = 40, Height = 40,
            TemplateWidth = 16, TemplateHeight = 16, Template = template, ImageName = "Nút gốc", SkipIfImageMissing = true };
        var click = new MissionStep { Name = "Bấm", Action = "double-click", Width = 40, Height = 40, X = 20, Y = 30, AnchorX = 10, AnchorY = 10,
            Sample = Convert.ToBase64String(new byte[147]) };
        var mission = new Mission { Version = 5, Repeats = 1, Timeout = 20, Steps = new List<MissionStep> { original, click } };
        items.AddRange(MissionRunner.Load(MissionRunner.Json.Serialize(mission)).Steps);
        typeof(MainWindow).GetMethod("RefreshSteps", fields).Invoke(form, new object[] { 1 });
        edit.Invoke(form, null);
        imageName.Text = "Thử đổi";
        match.Value = 98;
        matchTimeout.Value = 20;
        cancel.Invoke(form, null);
        Check(items[1].ImageName == "Nút gốc" && items[1].MatchPercent == 90 && items[1].MatchTimeoutSeconds == 5,
            "Cancelling keeps the saved image settings and timeout");
        edit.Invoke(form, null);
        name.Text = "Tìm thưởng";
        imageName.Text = "Nút nhận thưởng";
        match.Value = 96;
        matchTimeout.Value = 9;
        delay.Value = 1200;
        form.Show();
        Application.DoEvents();
        using (var screenshot = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(screenshot, new Rectangle(0, 0, form.Width, form.Height));
            screenshot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "step-editor-ui.png"), ImageFormat.Png);
        }
        save.Invoke(form, null);
        Check(items.Count == 3 && items[1].Name == "Tìm thưởng" && items[1].ImageName == "Nút nhận thưởng" && items[1].Delay == 1200 &&
            items[1].Template == template && items[1].MatchPercent == 96 && items[1].MatchTimeoutSeconds == 9 && items[1].SkipIfImageMissing,
            "Editing an imported step updates it in place and preserves its saved image and skip flag");

        steps.ClearSelection();
        steps.Rows[2].Selected = true;
        edit.Invoke(form, null);
        save.Invoke(form, null);
        Check(items[2].Action == "double-click" && items[2].X == 20 && items[2].Y == 30 && items[2].Sample == click.Sample && items[2].Delay == 0,
            "Editing a legacy double click preserves its action, point, sample and zero delay");

        steps.ClearSelection();
        steps.Rows[1].Selected = true;
        edit.Invoke(form, null);
        image.SetPixel(0, 0, Color.Gold);
        typeof(MainWindow).GetMethod("ReplacePreview", fields).Invoke(form, new object[] { image, "emulator-5554" });
        typeof(MainWindow).GetField("templateArea", fields).SetValue(form, new Rectangle(0, 0, 20, 20));
        save.Invoke(form, null);
        Check(items[1].Template != template && items[1].TemplateWidth == 20 && items[1].MatchPercent == 96,
            "A newly selected region replaces only the image target and keeps its cutoff");
        edit.Invoke(form, null);
        delay.Value = 0;
        save.Invoke(form, null);
        Check(items[1].Delay == 0 && items.Count == 3, "Editing an old inline pause does not insert a new Wait step");
        var updated = (Mission)typeof(MainWindow).GetMethod("CurrentMission", fields).Invoke(form, null);
        Check(MissionRunner.Load(MissionRunner.Json.Serialize(updated)).Steps[1].Name == "Tìm thưởng",
            "In-place edits survive the existing JSON format");
        typeof(MainWindow).GetMethod("ReplacePreview", fields).Invoke(form, new object[] { null, null });
    }

    private static void VerifyLoopModes(Adb adb)
    {
        const string legacy = "{\"Version\":3,\"Repeats\":99,\"Timeout\":10,\"Steps\":[]}";
        Mission old = MissionRunner.Load(legacy);
        Check(old.LoopMode == LoopMode.Count && old.Repeats == 99 && !old.RandomClick, "Older profiles retain their fixed repeat count without random clicks");
        var mission = new Mission { Version = 4, Repeats = 1, Timeout = 5, LoopMode = LoopMode.Manual,
            Steps = new List<MissionStep> { new MissionStep { Name = "Chờ", Action = "wait", Delay = 20 } } };
        MissionRunner.Validate(mission);
        using (var stop = new CancellationTokenSource())
        {
            int loops = 0;
            Expect<OperationCanceledException>(() => MissionRunner.Run(adb, Device, mission, s => {
                if (++loops == 3) stop.Cancel();
            }, stop.Token));
            Check(loops == 3, "Manual mode runs past the fixed count and stops on cancellation");
        }
        mission.LoopMode = LoopMode.Duration;
        Expect<InvalidDataException>(() => MissionRunner.Validate(mission));
        mission.DurationSeconds = 1;
        mission.Steps[0].Delay = 4000;
        var messages = new List<string>();
        var elapsed = Stopwatch.StartNew();
        MissionRunner.Run(adb, Device, mission, messages.Add, CancellationToken.None);
        Check(elapsed.ElapsedMilliseconds >= 500 && elapsed.ElapsedMilliseconds < 3000 && messages.Any(s => s.Contains("hết tổng thời lượng")),
            "Timed mode stops an in-progress wait when the overall duration expires");
        mission.LoopMode = LoopMode.Count;
        mission.Repeats = 2;
        mission.Steps[0].Delay = 0;
        mission.Steps.Add(new MissionStep { Name = "B2", Action = "wait" });
        messages.Clear();
        MissionRunner.Run(adb, Device, mission, messages.Add, CancellationToken.None, 1);
        Check(messages.Count == 3 && messages[0].StartsWith("Đang chạy lượt 1, bước 2/2") &&
            messages[1].StartsWith("Đang chạy lượt 2, bước 1/2") && messages[2].StartsWith("Đang chạy lượt 2, bước 2/2"),
            "Starting at a chosen step affects only the first loop and keeps the original step numbers");
    }

    private static void VerifyStepRepeats(Adb adb, string logPath)
    {
        var steps = new List<MissionStep> {
            new MissionStep { Name = "B1", Action = "key", KeyCode = 66, Repeats = 3 },
            new MissionStep { Name = "B2", Action = "key", KeyCode = 62 }
        };
        var mission = new Mission { Version = 6, Repeats = 2, Timeout = 1, Steps = steps };
        var json = MissionRunner.Json.Serialize(mission);
        mission = MissionRunner.Load(json.Replace("\"Repeats\":1", "\"LegacyIgnored\":1"));
        Check(mission.Repeats == 2 && mission.Steps[0].Repeats == 3 && mission.Steps[1].Repeats == 1,
            "JSON saves each step count and defaults older rows to one");
        var selected = new List<int>();
        MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None, 0, selected.Add);
        var expected = new[] { 66, 66, 66, 62, 66, 66, 66, 62 }.Select(code => "-s " + Device + " shell input keyboard keyevent " + code);
        Check(File.ReadAllLines(logPath).SequenceEqual(expected) && selected.SequenceEqual(new[] { 0, 1, 0, 1 }),
            "Each step repeats before advancing, independently within each full mission loop");
        File.Delete(logPath);
    }

    private static void VerifyImageStopsRepeat(Adb adb, string screenPath, string logPath)
    {
        byte[] originalScreen = File.ReadAllBytes(screenPath);
        var healArea = new Rectangle(10, 20, 20, 20);
        var confirmArea = new Rectangle(65, 80, 20, 20);
        var heal = new MissionStep { Name = "B37", Action = "find", Width = 100, Height = 120, TemplateWidth = 20,
            TemplateHeight = 20, MatchPercent = 100, MatchTimeoutSeconds = 1, ImageName = "hồi máu", Repeats = 1,
            RepeatUntilImageId = "confirm" };
        var confirm = new MissionStep { Name = "B39", Action = "find", Width = 100, Height = 120, TemplateWidth = 20,
            TemplateHeight = 20, MatchPercent = 100, MatchTimeoutSeconds = 1, ImageName = "xác nhận" };
        using (var first = new Bitmap(100, 120))
        using (var second = new Bitmap(100, 120))
        {
            using (var g = Graphics.FromImage(first))
            {
                g.Clear(Color.Black);
                g.FillRectangle(Brushes.Red, healArea);
            }
            using (var g = Graphics.FromImage(second))
            {
                g.Clear(Color.Black);
                g.FillRectangle(Brushes.Blue, confirmArea);
            }
            heal.Template = ScreenTemplate.Capture(first, healArea);
            confirm.Template = ScreenTemplate.Capture(second, confirmArea);
            var mission = new Mission { Version = 6, Repeats = 1, Timeout = 1,
                Steps = new List<MissionStep> { heal, new MissionStep { Name = "B38", Action = "wait" }, confirm } };
            mission = MissionRunner.Load(MissionRunner.Json.Serialize(mission).Replace(",\"RepeatTimeoutSeconds\":60", ""));
            Check(mission.Steps[0].RepeatMode == StepRepeatMode.UntilNextImage && mission.Steps[0].RepeatUntilImageId == null &&
                mission.Steps[0].RepeatTimeoutSeconds == 60 &&
                MissionRunner.NextImageStep(mission.Steps, 0) == mission.Steps[2],
                "Legacy image-stop settings default to 60 seconds and skip over wait rows to the next image");
            File.Delete(screenPath);
            first.Save(screenPath, ImageFormat.Png);
            var messages = new List<string>();
            string firstTap = "-s " + Device + " shell input mouse tap 20 30";
            string secondTap = "-s " + Device + " shell input mouse tap 75 90";
            int healed = 0;
            using (var safety = new CancellationTokenSource(6000))
                MissionRunner.Run(adb, Device, mission, message => {
                    messages.Add(message);
                    if (!message.Contains("Đã gửi click chuột trái tại (20, 30)") || ++healed != 2) return;
                    File.Delete(screenPath);
                    second.Save(screenPath, ImageFormat.Png);
                }, safety.Token);
            Check(File.ReadAllLines(logPath).SequenceEqual(new[] { firstTap, firstTap, secondTap }) &&
                messages.Any(s => s.Contains("Dừng lặp “B37”")) && messages.Any(s => s.Contains("bước 2/3 · B38 · Chờ")) &&
                messages.Any(s => s.Contains("bước 3/3 · B39 · Tìm điểm ảnh rồi click · ảnh")),
                "Image mode repeats beyond the stored count until the next image then preserves the next steps");
            File.Delete(logPath);
            File.Delete(screenPath);
            first.Save(screenPath, ImageFormat.Png);
            messages.Clear();
            mission.Steps[0].ImagePostWait = 5000;
            var clock = Stopwatch.StartNew();
            using (var safety = new CancellationTokenSource(8000))
                MissionRunner.Run(adb, Device, mission, message => {
                    messages.Add(message);
                    if (!message.Contains("Đã gửi click chuột trái tại (20, 30)")) return;
                    File.Delete(screenPath);
                    second.Save(screenPath, ImageFormat.Png);
                }, safety.Token);
            Check(clock.ElapsedMilliseconds < 4500 && File.ReadAllLines(logPath).SequenceEqual(new[] { firstTap, secondTap }) &&
                messages.Any(s => s.Contains("Thấy ảnh “xác nhận” của bước “B39”. Dừng lặp")),
                "Finding the target image interrupts the repeat wait immediately");
            File.Delete(logPath);
            File.Delete(screenPath);
            first.Save(screenPath, ImageFormat.Png);
            mission.Steps[0].RepeatTimeoutSeconds = 1;
            messages.Clear();
            clock.Restart();
            using (var safety = new CancellationTokenSource(8000))
                MissionRunner.Run(adb, Device, mission, messages.Add, safety.Token, stepStarted: index => {
                    if (index != 1) return;
                    File.Delete(screenPath);
                    second.Save(screenPath, ImageFormat.Png);
                });
            Check(clock.ElapsedMilliseconds >= 900 && clock.ElapsedMilliseconds < 4500 &&
                File.ReadAllLines(logPath).Last() == secondTap &&
                messages.Any(s => s.Contains("Đã hết 1 giây lặp bước “B37”. Chuyển sang bước kế tiếp.")),
                "The repeat deadline interrupts the wait and continues through subsequent steps");
            File.Delete(logPath);
            File.Delete(screenPath);
            using (var g = Graphics.FromImage(first)) g.FillRectangle(Brushes.Blue, confirmArea);
            first.Save(screenPath, ImageFormat.Png);
            mission.Steps[0].RepeatMode = StepRepeatMode.Count;
            mission.Steps[0].ImagePostWait = 0;
            mission.Steps[0].Repeats = 3;
            MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None);
            Check(File.ReadAllLines(logPath).SequenceEqual(new[] { firstTap, firstTap, firstTap, secondTap }),
                "Count mode ignores the next image and performs the exact chosen number of repeats");
            File.Delete(logPath);
        }
        File.WriteAllBytes(screenPath, originalScreen);
    }

    private static void VerifyRandomClick(Adb adb, string logPath)
    {
        var step = new MissionStep { Action = "find", Width = 1080, Height = 1920, TemplateWidth = 40, TemplateHeight = 56 };
        Point center = new Point(20, 28);
        var random = new Random(7);
        Point[] results = Enumerable.Range(0, 30).Select(i => MissionRunner.RandomizeClick(step, center, random)).ToArray();
        Check(results.Distinct().Count() > 1 && results.All(p => Math.Abs(p.X - center.X) <= 5 && Math.Abs(p.Y - center.Y) <= 7),
            "Random image clicks vary in a small region inside the detected template");
        step.Action = "double-click";
        step.Name = "Góc trên trái";
        var mission = new Mission { Version = 4, Repeats = 3, Timeout = 2, RandomClick = true, Steps = new List<MissionStep> { step } };
        mission = MissionRunner.Load(MissionRunner.Json.Serialize(mission));
        Check(mission.RandomClick, "Random-click setting survives JSON");
        File.Delete(logPath);
        MissionRunner.Run(adb, Device, mission, s => { }, CancellationToken.None);
        string[] lines = File.ReadAllLines(logPath);
        Check(lines.Length == 3 && lines.All(line => {
            string[] pair = line.Substring(("-s " + Device + " shell ").Length).Split(new[] { " && " }, StringSplitOptions.None);
            if (pair.Length != 2 || pair[0] != pair[1]) return false;
            string[] parts = pair[0].Split(' ');
            return int.Parse(parts[3]) >= 0 && int.Parse(parts[3]) <= 3 && int.Parse(parts[4]) >= 0 && int.Parse(parts[4]) <= 3;
        }), "Both clicks in a randomized double click use the same in-bounds coordinate");
        File.Delete(logPath);
    }

    private static void VerifyLoopEditor(MainWindow form)
    {
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var mode = (ComboBox)typeof(MainWindow).GetField("loopMode", fields).GetValue(form);
        var countOptions = (FlowLayoutPanel)typeof(MainWindow).GetField("countOptions", fields).GetValue(form);
        var durationOptions = (FlowLayoutPanel)typeof(MainWindow).GetField("durationOptions", fields).GetValue(form);
        var randomClick = (CheckBox)typeof(MainWindow).GetField("randomClick", fields).GetValue(form);
        var dialog = (Form)typeof(MainWindow).GetField("settingsDialog", fields).GetValue(form);
        Check(!mode.Visible && !randomClick.Visible, "Common runtime controls stay off the main screen");
        dialog.Show(form);
        Check(countOptions.Visible && !durationOptions.Visible, "Settings starts in fixed-count mode");
        mode.SelectedIndex = (int)LoopMode.Manual;
        Check(!countOptions.Visible && !durationOptions.Visible, "Manual mode hides count and duration controls");
        mode.SelectedIndex = (int)LoopMode.Duration;
        randomClick.Checked = true;
        var mission = (Mission)typeof(MainWindow).GetMethod("CurrentMission", fields).Invoke(form, null);
        Check(!countOptions.Visible && durationOptions.Visible && mission.LoopMode == LoopMode.Duration && mission.DurationSeconds == 60 && mission.RandomClick,
            "Timed mode shows its fields and saves the loop mode, duration, and random-click state");
        dialog.Hide();
    }

    private static void PaintButton(Bitmap screen, Rectangle area)
    {
        using (Graphics g = Graphics.FromImage(screen))
        {
            g.Clear(Color.MidnightBlue);
            g.FillRectangle(Brushes.DarkOrange, area);
            g.FillEllipse(Brushes.Yellow, area.X + 4, area.Y + 5, 21, 31);
            g.FillRectangle(Brushes.SeaGreen, area.X + 28, area.Y + 8, 27, 25);
            g.DrawLine(Pens.White, area.X + 35, area.Y + 21, area.Right - 2, area.Bottom - 3);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("OK: " + message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
}
