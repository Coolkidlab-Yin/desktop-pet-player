using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.Wave;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

[assembly: AssemblyTitle("DesktopPet")]
[assembly: AssemblyProduct("DesktopPet")]
[assembly: AssemblyCompany("Coolkid Lab")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Coolkid Lab")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace DesktopPetPlayer
{
    public static class Program
    {
        private const string MutexName = "DesktopPetPlayer-3F0C8B52-7A4E-4D19-B6E2-91C5D07A8E34";
        private const string ActivationEventName =
            "DesktopPetPlayer-Activate-C81A4F37-2E6B-4B90-A5D3-6F1E92B70C58";

        // 用 --pet 指定的圖包完整路徑；開機啟動登錄時要帶上同一個參數。
        internal static string PetArgument;

        private const string OfficialPage =
            "https://www.coolkidlab.com/workflows/windows-desktop-pet-builder.html";
        private const uint LoadLibrarySearchSystem32 = 0x00000800;

        // 與 lib\naudio\2.3.0 內的官方檔案逐位元組相同；build.ps1 也核對同一組值。
        private static readonly string[] AudioLibraryNames = { "NAudio.Core.dll", "NAudio.Wasapi.dll" };
        private static readonly string[] AudioLibraryHashes =
        {
            "4f8d8c4140146674b103c8a3c46fbc4c768a86c0012a167168e3f7da2b3e5c09",
            "a05e371abf96195770ac4f84653d987d63731fed528e98c7fe0d10ce66e37d7e"
        };

        // 核對後一直開著（只允許別人讀），行程期間檔案無法被換掉。
        private static FileStream[] _verifiedAudioLibraries;
        internal static string[] VerifiedAudioLibraryPaths;

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetDefaultDllDirectories(uint directoryFlags);

        // Main 與 VerifyInstallation 不得碰任何 NAudio 型別：核對要在組件載入之前跑完。
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                SetDefaultDllDirectories(LoadLibrarySearchSystem32);
            }
            catch (Exception)
            {
                // 舊系統沒有這個 API 時照常啟動。
            }

            if (args == null)
            {
                args = new string[0];
            }
            if (!VerifyInstallation())
            {
                bool quiet = args.Any(delegate(string value)
                {
                    return string.Equals(value, "--self-test", StringComparison.OrdinalIgnoreCase);
                });
                if (!quiet)
                {
                    MessageBox.Show(
                        "程式檔案不完整或被改過，請回官方頁面重新下載：\n" + OfficialPage,
                        "桌面寵物", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                return 3;
            }
            return Run(args);
        }

        private static bool VerifyInstallation()
        {
            FileStream[] streams = new FileStream[AudioLibraryNames.Length];
            string[] paths = new string[AudioLibraryNames.Length];
            bool ok = false;
            try
            {
                // 設定檔可以把組件導去別處，正式發布不帶它。
                // 兩個路徑都看：前者是慣例位置，後者是 CLR 實際會讀的那一個。
                string configFile = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile;
                if (File.Exists(Assembly.GetExecutingAssembly().Location + ".config") ||
                    (!string.IsNullOrEmpty(configFile) && File.Exists(configFile)))
                {
                    return false;
                }
                for (int i = 0; i < AudioLibraryNames.Length; i++)
                {
                    paths[i] = Path.GetFullPath(
                        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, AudioLibraryNames[i]));
                    streams[i] = new FileStream(paths[i], FileMode.Open, FileAccess.Read, FileShare.Read);
                    byte[] hash;
                    using (SHA256CryptoServiceProvider sha = new SHA256CryptoServiceProvider())
                    {
                        hash = sha.ComputeHash(streams[i]);
                    }
                    StringBuilder hex = new StringBuilder(hash.Length * 2);
                    foreach (byte b in hash)
                    {
                        hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                    }
                    if (!string.Equals(hex.ToString(), AudioLibraryHashes[i], StringComparison.Ordinal))
                    {
                        return false;
                    }
                }
                _verifiedAudioLibraries = streams;
                VerifiedAudioLibraryPaths = paths;
                ok = true;
                return true;
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
                return false;
            }
            finally
            {
                if (!ok)
                {
                    foreach (FileStream stream in streams)
                    {
                        if (stream != null)
                        {
                            stream.Dispose();
                        }
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int Run(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(
                object sender, UnhandledExceptionEventArgs eventArgs)
            {
                Exception unhandled = eventArgs.ExceptionObject as Exception;
                if (unhandled != null)
                {
                    ErrorLog.Write(unhandled);
                }
            };
            if (args == null)
            {
                args = new string[0];
            }
            bool demo = args.Any(delegate(string value)
            {
                return string.Equals(value, "--demo", StringComparison.OrdinalIgnoreCase);
            });
            bool selfTest = args.Any(delegate(string value)
            {
                return string.Equals(value, "--self-test", StringComparison.OrdinalIgnoreCase);
            });
#if DEBUG
            bool debugBackground = args.Any(delegate(string value)
            {
                return string.Equals(value, "--debug-background", StringComparison.OrdinalIgnoreCase);
            });
            bool renderTest = args.Any(delegate(string value)
            {
                return string.Equals(value, "--render-test", StringComparison.OrdinalIgnoreCase);
            });
#else
            // 測試旗標只在 DEBUG 建置有效。
            bool debugBackground = false;
            bool renderTest = false;
#endif

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (!selfTest && !renderTest)
                    {
                        if (!TrySignalActivationEvent(ActivationEventName))
                        {
                            MessageBox.Show(
                                "桌面寵物正在執行，但無法喚回視窗。請從系統列離開後再重新啟動。",
                                "桌面寵物",
                                MessageBoxButton.OK,
                                MessageBoxImage.Warning);
                        }
                    }
                    return 2;
                }

                try
                {
                    AssetCatalog assets = new AssetCatalog(ResolvePetDirectory(args));
                    assets.ValidateAll();
                    if (selfTest)
                    {
                        return 0;
                    }

                    Application app = new Application();
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    app.DispatcherUnhandledException += delegate(
                        object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs eventArgs)
                    {
                        ErrorLog.Write(eventArgs.Exception);
                        eventArgs.Handled = true;
                        if (!renderTest)
                        {
                            MessageBox.Show(
                                "桌面寵物遇到未預期錯誤，錯誤已記錄在：\n" + ErrorLog.DisplayPath,
                                assets.PetName, MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                        app.Shutdown(1);
                    };
                    PetWindow window = new PetWindow(
                        assets, demo, debugBackground, renderTest);
                    using (EventWaitHandle activationEvent =
                        new EventWaitHandle(
                            false,
                            EventResetMode.AutoReset,
                            ActivationEventName))
                    {
                        RegisteredWaitHandle activationRegistration =
                            ThreadPool.RegisterWaitForSingleObject(
                                activationEvent,
                                delegate(object state, bool timedOut)
                                {
                                    try
                                    {
                                        if (!app.Dispatcher.HasShutdownStarted)
                                        {
                                            app.Dispatcher.BeginInvoke(
                                                new Action(
                                                    window.RestoreToVisibleState));
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        ErrorLog.Write(ex);
                                    }
                                },
                                null,
                                Timeout.Infinite,
                                false);
                        try
                        {
                            return app.Run(window);
                        }
                        finally
                        {
                            activationRegistration.Unregister(null);
                        }
                    }
                }
                catch (Exception ex)
                {
                    ErrorLog.Write(ex);
                    if (!selfTest && !renderTest)
                    {
                        MessageBox.Show(
                            "桌面寵物啟動失敗：\n" + ex.Message +
                            "\n\n錯誤已記錄在：\n" + ErrorLog.DisplayPath,
                            "桌面寵物", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    return 1;
                }
            }
        }

        // 圖包位置：--pet <資料夾> → 環境變數 DESKTOP_PET_ROOT → <exe 所在資料夾>\pet
        private static string ResolvePetDirectory(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--pet", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    throw new ArgumentException("--pet 後面要接圖包資料夾的路徑。");
                }
                string full = ToLocalFullPath(args[i + 1]);
                if (full.EndsWith("\\", StringComparison.Ordinal))
                {
                    // 避免登錄成 "C:\pet\" 時結尾反斜線把引號吃掉。
                    full += ".";
                }
                PetArgument = full;
                return full;
            }

            string fromEnvironment = Environment.GetEnvironmentVariable("DESKTOP_PET_ROOT");
            if (!string.IsNullOrWhiteSpace(fromEnvironment))
            {
                return ToLocalFullPath(fromEnvironment);
            }
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pet");
        }

        // 圖包只能放在本機磁碟：網路位置與裝置路徑一律拒絕（也避免被寫進開機啟動機碼）。
        // 只做字串判斷與本機磁碟類型查詢，不碰檔案系統。
        private static string ToLocalFullPath(string value)
        {
            const string message = "圖包資料夾必須放在這台電腦的磁碟上，不支援網路位置或裝置路徑。";
            string raw = value.Trim().Replace('/', '\\');
            if (raw.StartsWith("\\\\", StringComparison.Ordinal))
            {
                throw new ArgumentException(message);
            }
            string full = Path.GetFullPath(raw);
            if (full.StartsWith("\\\\", StringComparison.Ordinal))
            {
                throw new ArgumentException(message);
            }
            // 只接受「磁碟代號:\」開頭；\??\ 這類其他寫法不靠後面的例外碰巧擋下。
            string root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root) || root.Length != 3 || !char.IsLetter(root[0]) ||
                root[1] != ':' || root[2] != '\\' ||
                new DriveInfo(root).DriveType == DriveType.Network)
            {
                throw new ArgumentException(message);
            }
            return full;
        }

        internal static bool TrySignalActivationEvent(
            string eventName)
        {
            if (string.IsNullOrWhiteSpace(eventName))
            {
                return false;
            }

            try
            {
                using (EventWaitHandle activationEvent =
                    EventWaitHandle.OpenExisting(eventName))
                {
                    return activationEvent.Set();
                }
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    internal sealed class AssetCatalog
    {
        public const string Idle = "idle.png";
        public const string StandRight = "stand-right.png";
        public const string WalkRight = "walk-right.png";
        public const string RunRight = "run-right.png";
        public const string Sit = "sit.png";
        public const string Sleep = "sleep.png";
        public const string Cuddle = "cuddle.png";

        // 九宮格順序；中間那格用 idle.png。
        public static readonly string[] GazeNames =
        {
            "gaze-up-left.png", "gaze-up.png", "gaze-up-right.png",
            "gaze-left.png", Idle, "gaze-right.png",
            "gaze-down-left.png", "gaze-down.png", "gaze-down-right.png"
        };

        public static readonly string[] NodNames =
        {
            "nod-up.png", "nod-down-1.png", "nod-down-2.png", "nod-down-3.png", "nod-rebound.png"
        };

        private static readonly string[] OptionalNames =
        {
            StandRight, WalkRight, RunRight, Sit, Sleep, Cuddle,
            "gaze-up-left.png", "gaze-up.png", "gaze-up-right.png", "gaze-left.png",
            "gaze-right.png", "gaze-down-left.png", "gaze-down.png", "gaze-down-right.png",
            "nod-up.png", "nod-down-1.png", "nod-down-2.png", "nod-down-3.png", "nod-rebound.png"
        };

        private readonly Dictionary<string, BitmapSource> _cache;

        public AssetCatalog(string petDirectory)
        {
            PetDirectory = petDirectory;
            PetName = "桌面小精靈";
            _cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        }

        public string PetDirectory { get; private set; }

        public string PetName { get; private set; }

        public string IconPath
        {
            get { return Path.Combine(PetDirectory, "icon.ico"); }
        }

        public bool Has(string name)
        {
            return _cache.ContainsKey(name);
        }

        public bool HasAll(string[] names)
        {
            return names.All(Has);
        }

        public BitmapSource Get(string name)
        {
            BitmapSource cached;
            if (_cache.TryGetValue(name, out cached))
            {
                return cached;
            }
            throw new FileNotFoundException("找不到圖包裡的圖：" + name, name);
        }

        // 圖包可能是別人傳來的：先看檔案大小與宣告的寬高再解碼，
        // 免得一張很小的檔案宣告超大尺寸，解開就把記憶體吃光。
        private const long MaxImageBytes = 10L * 1024 * 1024;
        private const int MaxImageSide = 2048;
        private const long MaxIconBytes = 2L * 1024 * 1024;
        private const long MaxIniBytes = 4096;
        private const int MaxNameLength = 30;

        private void Load(string name)
        {
            string path = Path.Combine(PetDirectory, name);
            BitmapSource image;
            try
            {
                // 開檔後同一個 stream 檢查大小再解碼；FileShare.Read 讓別人在這期間改不了檔。
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length > MaxImageBytes)
                    {
                        throw new InvalidDataException("圖包裡的圖檔案太大（上限 10 MB）：" + name);
                    }
                    // DelayCreation：只讀檔頭拿寬高，不解像素。限定 PNG 解碼器，不讓其他格式混進來。
                    BitmapFrame header = new PngBitmapDecoder(
                        stream,
                        BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                        BitmapCacheOption.None).Frames[0];
                    if (header.PixelWidth > MaxImageSide || header.PixelHeight > MaxImageSide)
                    {
                        throw new InvalidDataException(
                            "圖包裡的圖尺寸太大（每邊上限 " + MaxImageSide + " 像素）：" + name);
                    }
                    stream.Position = 0;
                    image = new PngBitmapDecoder(
                        stream,
                        BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
                        BitmapCacheOption.OnLoad).Frames[0];
                }
                image.Freeze();
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidDataException(
                    "圖包裡的圖解不開（可能不是正常的 PNG）：" + name, ex);
            }
            if (image.PixelWidth <= 0 || image.PixelHeight <= 0)
            {
                throw new InvalidDataException("圖包裡的圖尺寸無效：" + name);
            }
            _cache[name] = image;
        }

        // 驗證過的 icon.ico 內容；系統匣圖示從這裡建，不再從路徑重讀。
        public byte[] IconBytes { get; private set; }

        public void ValidateAll()
        {
            if (!Directory.Exists(PetDirectory))
            {
                throw new DirectoryNotFoundException(
                    "找不到圖包資料夾：" + Path.GetFileName(Path.GetFullPath(PetDirectory)));
            }

            string idlePath = Path.Combine(PetDirectory, Idle);
            if (!File.Exists(idlePath))
            {
                throw new FileNotFoundException("找不到圖包必備的圖：" + Idle, Idle);
            }
            Load(Idle);

            foreach (string name in OptionalNames)
            {
                if (File.Exists(Path.Combine(PetDirectory, name)))
                {
                    Load(name);
                }
            }

            if (File.Exists(IconPath))
            {
                byte[] iconBytes;
                using (FileStream stream = new FileStream(IconPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length > MaxIconBytes)
                    {
                        throw new InvalidDataException("圖包裡的圖示檔案太大（上限 2 MB）：icon.ico");
                    }
                    iconBytes = new byte[stream.Length];
                    int offset = 0;
                    while (offset < iconBytes.Length)
                    {
                        int read = stream.Read(iconBytes, offset, iconBytes.Length - offset);
                        if (read <= 0)
                        {
                            throw new InvalidDataException("圖包裡的圖示讀取不完整：icon.ico");
                        }
                        offset += read;
                    }
                }
                try
                {
                    using (new Drawing.Icon(new MemoryStream(iconBytes)))
                    {
                    }
                }
                catch (Exception ex)
                {
                    throw new InvalidDataException("圖包裡的圖示解不開：icon.ico", ex);
                }
                IconBytes = iconBytes;
            }

            string iniPath = Path.Combine(PetDirectory, "pet.ini");
            // 太大的 pet.ini 不讀，名字用預設值。
            if (File.Exists(iniPath))
            {
                using (FileStream stream = new FileStream(iniPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length <= MaxIniBytes)
                    {
                        using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                        {
                            string rawLine;
                            while ((rawLine = reader.ReadLine()) != null)
                            {
                                string line = rawLine.Trim();
                                int separator = line.IndexOf('=');
                                if (separator > 0 &&
                                    string.Equals(line.Substring(0, separator).Trim(), "name",
                                        StringComparison.OrdinalIgnoreCase))
                                {
                                    string petName = SanitizeName(line.Substring(separator + 1));
                                    if (petName.Length > 0)
                                    {
                                        PetName = petName;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        // 拿掉控制字元、雙向文字等格式字元、未指派碼位、孤立代理字元與分行符號，再截到 30 字。
        internal static string SanitizeName(string value)
        {
            StringBuilder kept = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                bool pair = char.IsSurrogatePair(value, i);
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(value, i);
                bool drop =
                    category == UnicodeCategory.Control ||
                    category == UnicodeCategory.Format ||
                    category == UnicodeCategory.OtherNotAssigned ||
                    category == UnicodeCategory.Surrogate ||
                    category == UnicodeCategory.LineSeparator ||
                    category == UnicodeCategory.ParagraphSeparator;
                if (!drop)
                {
                    kept.Append(value[i]);
                    if (pair)
                    {
                        kept.Append(value[i + 1]);
                    }
                }
                if (pair)
                {
                    i++;
                }
            }
            string result = kept.ToString().Trim();
            if (result.Length > MaxNameLength)
            {
                int cut = MaxNameLength;
                if (char.IsHighSurrogate(result[cut - 1]))
                {
                    cut--;
                }
                result = result.Substring(0, cut).Trim();
            }
            return result;
        }
    }

    internal enum PetState
    {
        Idle,
        Dragging,
        Walking,
        Running,
        Sitting,
        Sleeping,
        Cuddling
    }

    internal sealed class MusicReactiveAudioAnalyzer : IDisposable
    {
        private readonly object _gate = new object();
        private WasapiLoopbackCapture _capture;
        private volatile float _level;
        private int _beatPending;
        private long _lastDataTicks;
        private double _kickLowPassState;
        private double _subBassState;
        private double _kickAverage;
        private double _previousKickEnergy;
        private DateTime _lastBeat = DateTime.MinValue;

        public float Level
        {
            get
            {
                long lastData = Interlocked.Read(ref _lastDataTicks);
                if (lastData == 0 ||
                    DateTime.UtcNow.Ticks - lastData > TimeSpan.FromMilliseconds(320).Ticks)
                {
                    return 0.0f;
                }
                return _level;
            }
        }

        public bool IsRunning
        {
            get
            {
                lock (_gate)
                {
                    return _capture != null;
                }
            }
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_capture != null)
                {
                    return;
                }

                VerifyAudioLibraryLocations();
                WasapiLoopbackCapture capture = new WasapiLoopbackCapture();
                capture.DataAvailable += CaptureDataAvailable;
                capture.RecordingStopped += CaptureRecordingStopped;
                try
                {
                    capture.StartRecording();
                    _capture = capture;
                }
                catch
                {
                    capture.DataAvailable -= CaptureDataAvailable;
                    capture.RecordingStopped -= CaptureRecordingStopped;
                    capture.Dispose();
                    throw;
                }
            }
        }

        // 防 GAC 或設定把組件導去別處：實際載入的必須是啟動時核對過的那兩個檔。
        private static void VerifyAudioLibraryLocations()
        {
            string[] verified = Program.VerifiedAudioLibraryPaths;
            string core = typeof(WaveFormat).Assembly.Location;
            string wasapi = typeof(WasapiLoopbackCapture).Assembly.Location;
            if (verified == null || verified.Length != 2 ||
                string.IsNullOrEmpty(core) || string.IsNullOrEmpty(wasapi) ||
                !string.Equals(Path.GetFullPath(core), verified[0], StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetFullPath(wasapi), verified[1], StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "音訊組件的載入位置與啟動時核對的不同，音樂律動不啟動：" + core + " | " + wasapi);
            }
        }

        public bool ConsumeBeat()
        {
            return Interlocked.Exchange(ref _beatPending, 0) != 0;
        }

        public void Stop()
        {
            WasapiLoopbackCapture capture;
            lock (_gate)
            {
                capture = _capture;
                _capture = null;
            }
            if (capture != null)
            {
                capture.DataAvailable -= CaptureDataAvailable;
                capture.RecordingStopped -= CaptureRecordingStopped;
                try
                {
                    capture.StopRecording();
                }
                catch (Exception ex)
                {
                    ErrorLog.Write(ex);
                }
                capture.Dispose();
            }
            _level = 0.0f;
            Interlocked.Exchange(ref _beatPending, 0);
            Interlocked.Exchange(ref _lastDataTicks, 0);
            _kickLowPassState = 0.0;
            _subBassState = 0.0;
            _kickAverage = 0.0;
            _previousKickEnergy = 0.0;
        }

        public void Dispose()
        {
            Stop();
        }

        private void CaptureDataAvailable(object sender, WaveInEventArgs e)
        {
            WasapiLoopbackCapture capture = sender as WasapiLoopbackCapture;
            if (capture == null || e.BytesRecorded <= 0)
            {
                return;
            }

            WaveFormat format = capture.WaveFormat;
            int channels = Math.Max(1, format.Channels);
            int bytesPerSample = Math.Max(1, format.BitsPerSample / 8);
            int frameSize = channels * bytesPerSample;
            if ((bytesPerSample != 2 && bytesPerSample != 4) || frameSize <= 0)
            {
                return;
            }

            int frameCount = e.BytesRecorded / frameSize;
            if (frameCount <= 0)
            {
                return;
            }

            double sampleRate = Math.Max(8000, format.SampleRate);
            double kickAlpha = 1.0 - Math.Exp(
                -2.0 * Math.PI * 190.0 / sampleRate);
            double subBassAlpha = 1.0 - Math.Exp(
                -2.0 * Math.PI * 38.0 / sampleRate);
            double totalSquares = 0.0;
            double kickSquares = 0.0;
            int validFrames = 0;

            for (int frame = 0; frame < frameCount; frame++)
            {
                int frameOffset = frame * frameSize;
                double mono = 0.0;
                for (int channel = 0; channel < channels; channel++)
                {
                    int sampleOffset = frameOffset + channel * bytesPerSample;
                    double sample = bytesPerSample == 4
                        ? BitConverter.ToSingle(e.Buffer, sampleOffset)
                        : BitConverter.ToInt16(e.Buffer, sampleOffset) / 32768.0;
                    if (double.IsNaN(sample) || double.IsInfinity(sample))
                    {
                        sample = 0.0;
                    }
                    mono += Clamp(sample, -1.0, 1.0);
                }
                mono /= channels;
                _kickLowPassState +=
                    kickAlpha * (mono - _kickLowPassState);
                _subBassState +=
                    subBassAlpha * (mono - _subBassState);
                double kickBand = _kickLowPassState - _subBassState;
                totalSquares += mono * mono;
                kickSquares += kickBand * kickBand;
                validFrames++;
            }

            if (validFrames <= 0)
            {
                return;
            }

            double rms = Math.Sqrt(totalSquares / validFrames);
            double kick = Math.Sqrt(kickSquares / validFrames);
            double baseline = _kickAverage > 0.0001 ? _kickAverage : kick;
            double onset = kick - _previousKickEnergy;
            _previousKickEnergy =
                _previousKickEnergy * 0.45 + kick * 0.55;
            _kickAverage = baseline * 0.96 + kick * 0.04;
            _level = (float)Clamp((rms - 0.0025) * 8.0, 0.0, 1.0);
            Interlocked.Exchange(ref _lastDataTicks, DateTime.UtcNow.Ticks);

            DateTime now = DateTime.UtcNow;
            bool strongKick =
                kick > Math.Max(0.0035, baseline * 1.45);
            bool sharpAttack =
                onset > Math.Max(0.0008, baseline * 0.14);
            bool kickDominant =
                rms > 0.0025 && kick > rms * 0.28;
            if (strongKick &&
                sharpAttack &&
                kickDominant &&
                (now - _lastBeat).TotalMilliseconds >= 210.0)
            {
                _lastBeat = now;
                Interlocked.Exchange(ref _beatPending, 1);
            }
        }

        private void CaptureRecordingStopped(object sender, StoppedEventArgs e)
        {
            if (e.Exception != null)
            {
                ErrorLog.Write(e.Exception);
            }
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }

    internal sealed class PetWindow : Window
    {
        private const double WindowWidth = 440.0;
        private const double WindowHeight = 420.0;
        private const double StageWidth = 420.0;
        private const double StageHeight = 390.0;

        private readonly AssetCatalog _assets;
        private readonly string _petName;
        private readonly bool _hasNod;
        private readonly bool _demoMode;
        private readonly bool _renderTest;
        private readonly Random _random;
        private readonly System.Diagnostics.Stopwatch _frameClock;
        private readonly DispatcherTimer _frameTimer;
        private readonly DispatcherTimer _singleClickTimer;
#if DEBUG
        private DispatcherTimer _renderTestTimer;
#endif
        private Drawing.Icon _customTrayIcon;
        private readonly Canvas _stage;
        private readonly Canvas _idleLayer;
        private readonly Image _bodyImage;
        private readonly Image _poseImage;
        private readonly ScaleTransform _stageScale;
        private readonly ScaleTransform _idleBreathScale;
        private readonly RotateTransform _idleSwayRotation;
        private readonly TranslateTransform _idleTranslation;
        private readonly ScaleTransform _poseMirror;
        private readonly ScaleTransform _poseScale;
        private readonly RotateTransform _poseRotation;
        private readonly TranslateTransform _poseTranslation;
        private readonly Forms.NotifyIcon _trayIcon;
        private readonly PetSettings _settings;
        private readonly MusicReactiveAudioAnalyzer _musicAnalyzer;
        private readonly BitmapSource[] _gazeFullFrames;
        private readonly BitmapSource[] _musicNodFullFrames;

        private PetState _state;
        private DateTime _stateStarted;
        private TimeSpan _stateDuration;
        private DateTime _nextAutonomousAction;
        private bool _autonomyPaused;
        private bool _isClosing;
        private bool _isDragging;
        private bool _pendingDoubleClick;
        private Drawing.Point _dragStartCursor;
        private double _dragStartLeft;
        private double _dragStartTop;
        private double _moveTargetLeft;
        private double _moveTargetTop;
        private string _currentPoseAsset;
        private double _petScale;
        private int _facingDirection;
        private double _currentHeadX;
        private double _currentHeadY;
        private int _gazeRow = 1;
        private int _gazeColumn = 1;
        private long _lastFrameTimestamp;
        private double _velocityX;
        private double _velocityY;
        private double _motionSpeed;
        private double _stridePhase;
        private bool _musicReactiveEnabled;
        private double _musicReactiveStrength;
        private double _musicMotionLevel;
        private double _musicBeatEnvelope;
        private double _musicNodElapsed = 1.0;
        private int _musicNodFrameIndex;

        public PetWindow(
            AssetCatalog assets,
            bool demoMode,
            bool debugBackground,
            bool renderTest)
        {
            _assets = assets;
            _petName = assets.PetName;
            _demoMode = demoMode;
            _renderTest = renderTest;
            _random = new Random();
            _frameClock = System.Diagnostics.Stopwatch.StartNew();
            _settings = PetSettings.Load();
            _petScale = Clamp(_settings.Scale, 0.55, 1.15);
            _autonomyPaused = _settings.AutonomyPaused;
            _hasNod = _assets.HasAll(AssetCatalog.NodNames);
            _musicReactiveEnabled = _hasNod && _settings.MusicReactiveEnabled;
            _musicReactiveStrength = Clamp(_settings.MusicReactiveStrength, 0.55, 1.45);
            _musicAnalyzer = new MusicReactiveAudioAnalyzer();
            // 八張 gaze 不齊時九格都放 idle.png，頭跟著滑鼠的邏輯照跑但畫面不變。
            _gazeFullFrames = AssetCatalog.GazeNames.Select(delegate(string name)
            {
                return _assets.HasAll(AssetCatalog.GazeNames)
                    ? _assets.Get(name)
                    : _assets.Get(AssetCatalog.Idle);
            }).ToArray();
            _musicNodFullFrames = _hasNod
                ? AssetCatalog.NodNames.Select(delegate(string name) { return _assets.Get(name); }).ToArray()
                : null;
            _facingDirection = 1;

            Width = WindowWidth;
            Height = WindowHeight;
            AllowsTransparency = true;
            Background = debugBackground
                ? new SolidColorBrush(Color.FromRgb(37, 42, 49))
                : Brushes.Transparent;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = _settings.Topmost;
            Focusable = false;
            Title = _petName;

            Canvas root = new Canvas();
            root.Width = WindowWidth;
            root.Height = WindowHeight;
            root.Background = debugBackground
                ? new SolidColorBrush(Color.FromRgb(37, 42, 49))
                : Brushes.Transparent;
            Content = root;

            _stage = new Canvas();
            _stage.Width = StageWidth;
            _stage.Height = StageHeight;
            _stage.Background = Brushes.Transparent;
            _stage.RenderTransformOrigin = new Point(0.5, 1.0);
            _stageScale = new ScaleTransform(_petScale, _petScale);
            _stage.RenderTransform = _stageScale;
            Canvas.SetLeft(_stage, (WindowWidth - StageWidth) / 2.0);
            Canvas.SetTop(_stage, WindowHeight - StageHeight - 8.0);
            root.Children.Add(_stage);

            _idleLayer = new Canvas();
            _idleLayer.Width = StageWidth;
            _idleLayer.Height = StageHeight;
            _idleLayer.RenderTransformOrigin = new Point(0.5, 1.0);
            TransformGroup idleTransforms = new TransformGroup();
            _idleBreathScale = new ScaleTransform(1.0, 1.0);
            _idleSwayRotation = new RotateTransform();
            _idleTranslation = new TranslateTransform();
            idleTransforms.Children.Add(_idleBreathScale);
            idleTransforms.Children.Add(_idleSwayRotation);
            idleTransforms.Children.Add(_idleTranslation);
            _idleLayer.RenderTransform = idleTransforms;
            _stage.Children.Add(_idleLayer);

            _bodyImage = CreateImage(_assets.Get(AssetCatalog.Idle));
            _idleLayer.Children.Add(_bodyImage);

            _poseImage = new Image();
            _poseImage.Stretch = Stretch.Fill;
            _poseImage.Visibility = Visibility.Collapsed;
            _poseImage.RenderTransformOrigin = new Point(0.5, 1.0);
            TransformGroup poseTransforms = new TransformGroup();
            // 圖包的側面圖臉朝右；下面的走跑動畫數值是照臉朝左的圖調的，
            // 所以側面圖先在這裡鏡像成臉朝左，其餘數值維持原樣。
            _poseMirror = new ScaleTransform(1.0, 1.0);
            poseTransforms.Children.Add(_poseMirror);
            _poseScale = new ScaleTransform(1.0, 1.0);
            _poseRotation = new RotateTransform();
            _poseTranslation = new TranslateTransform();
            poseTransforms.Children.Add(_poseScale);
            poseTransforms.Children.Add(_poseRotation);
            poseTransforms.Children.Add(_poseTranslation);
            _poseImage.RenderTransform = poseTransforms;
            _stage.Children.Add(_poseImage);

            BuildContextMenu();
            _trayIcon = BuildTrayIcon();

            _frameTimer = new DispatcherTimer(DispatcherPriority.Render);
            _frameTimer.Interval = TimeSpan.FromMilliseconds(8);
            _frameTimer.Tick += FrameTick;

            _singleClickTimer = new DispatcherTimer();
            _singleClickTimer.Interval = TimeSpan.FromMilliseconds(260);
            _singleClickTimer.Tick += delegate
            {
                _singleClickTimer.Stop();
                if (!_pendingDoubleClick && !_isDragging)
                {
                    TriggerClickReaction();
                }
                _pendingDoubleClick = false;
            };

            _stage.MouseLeftButtonDown += StageMouseLeftButtonDown;
            _stage.MouseLeftButtonUp += StageMouseLeftButtonUp;
            _stage.MouseMove += StageMouseMove;
            _stage.MouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (_stage.ContextMenu != null)
                {
                    _stage.ContextMenu.IsOpen = true;
                    e.Handled = true;
                }
            };

            Loaded += WindowLoaded;
            Closing += WindowClosing;
        }

        private static Image CreateImage(BitmapSource source)
        {
            Image image = new Image();
            image.Source = source;
            image.Stretch = Stretch.Fill;
            image.SnapsToDevicePixels = true;
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            PlaceOnStage(image, source);
            return image;
        }

        // 所有圖都以原始像素大小、底部置中畫在 stage 上；比 stage 大才等比例縮小。
        private static void PlaceOnStage(Image image, BitmapSource frame)
        {
            double fit = Math.Min(1.0, Math.Min(
                StageWidth / frame.PixelWidth, StageHeight / frame.PixelHeight));
            image.Width = frame.PixelWidth * fit;
            image.Height = frame.PixelHeight * fit;
            Canvas.SetLeft(image, (StageWidth - image.Width) / 2.0);
            Canvas.SetTop(image, StageHeight - image.Height);
        }

        private void SetBodyFrame(BitmapSource frame)
        {
            _bodyImage.Source = frame;
            PlaceOnStage(_bodyImage, frame);
        }

        private void WindowLoaded(object sender, RoutedEventArgs e)
        {
            Rect work = SystemParameters.WorkArea;
            double defaultLeft = work.Right - Width - 30.0;
            double defaultTop = work.Bottom - Height + 12.0;
            Left = IsFinite(_settings.Left) ? Clamp(_settings.Left, SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width) : defaultLeft;
            Top = IsFinite(_settings.Top) ? Clamp(_settings.Top, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height) : defaultTop;

            SetIdle();
            ScheduleNextAutonomousAction();
            _frameTimer.Start();
            if (_musicReactiveEnabled && !_renderTest)
            {
                StartMusicReactiveCapture();
            }
#if DEBUG
            if (_renderTest)
            {
                _renderTestTimer = new DispatcherTimer();
                _renderTestTimer.Interval = TimeSpan.FromMilliseconds(600);
                _renderTestTimer.Tick += delegate
                {
                    _renderTestTimer.Stop();
                    RunValidationFrame();
                    CaptureVisualTree();
                    Close();
                };
                _renderTestTimer.Start();
            }
#endif
        }

#if DEBUG
        internal void CaptureVisualTree()
        {
            int width = Math.Max(1, (int)Math.Ceiling(StageWidth));
            int height = Math.Max(1, (int)Math.Ceiling(StageHeight));
            RenderTargetBitmap render = new RenderTargetBitmap(
                width, height, 96.0, 96.0, PixelFormats.Pbgra32);
            render.Render(_stage);
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(render));
            string path = Environment.GetEnvironmentVariable("DESKTOP_PET_RENDER_PATH");
            if (string.IsNullOrWhiteSpace(path))
            {
                path = Path.Combine(Path.GetTempPath(),
                    "DesktopPet-render-" +
                    System.Diagnostics.Process.GetCurrentProcess().Id.ToString(
                        CultureInfo.InvariantCulture) + ".png");
            }
            using (FileStream stream = File.Create(path))
            {
                encoder.Save(stream);
            }
        }

        internal void RunValidationFrame()
        {
            UpdateBreathing(1.0 / 60.0);
            int gazeIndex;
            string gazeValue = Environment.GetEnvironmentVariable(
                "DESKTOP_PET_GAZE_INDEX");
            if (int.TryParse(
                gazeValue,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out gazeIndex) &&
                gazeIndex >= 0 &&
                gazeIndex < _gazeFullFrames.Length)
            {
                SetGazeFrame(gazeIndex / 3, gazeIndex % 3);
            }
            else
            {
                UpdateHeadAndEyes();
            }
            UpdateLayout();
        }
#endif

        private void WindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_isClosing)
            {
                return;
            }

            _isClosing = true;
            _frameTimer.Stop();
            _singleClickTimer.Stop();
#if DEBUG
            if (_renderTestTimer != null)
            {
                _renderTestTimer.Stop();
            }
#endif
            _musicAnalyzer.Dispose();

            SaveCurrentSettings();

            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            if (_customTrayIcon != null)
            {
                _customTrayIcon.Dispose();
            }
            Application.Current.Shutdown();
        }

        private void ExitApplication()
        {
            Close();
        }

        private Forms.NotifyIcon BuildTrayIcon()
        {
            Forms.NotifyIcon icon = new Forms.NotifyIcon();
            // NotifyIcon.Text 超過 63 字會丟例外。
            icon.Text = _petName.Length > 63 ? _petName.Substring(0, 63) : _petName;
            icon.Visible = true;
            icon.Icon = Drawing.SystemIcons.Application;
            if (_assets.IconBytes != null)
            {
                try
                {
                    _customTrayIcon = new Drawing.Icon(new MemoryStream(_assets.IconBytes));
                    icon.Icon = _customTrayIcon;
                }
                catch (Exception ex)
                {
                    ErrorLog.Write(ex);
                }
            }

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("顯示" + _petName, null, delegate
            {
                Dispatcher.BeginInvoke(
                    new Action(RestoreToVisibleState));
            });
            menu.Items.Add("隱藏" + _petName, null, delegate
            {
                Dispatcher.BeginInvoke(new Action(Hide));
            });
            menu.Items.Add(new Forms.ToolStripSeparator());
            if (_assets.Has(AssetCatalog.RunRight))
            {
                menu.Items.Add("讓" + _petName + "跑一跑", null, delegate
                {
                    Dispatcher.BeginInvoke(new Action(StartManualRun));
                });
                menu.Items.Add(new Forms.ToolStripSeparator());
            }
            menu.Items.Add("離開", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(ExitApplication));
            });
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (IsVisible)
                    {
                        Hide();
                    }
                    else
                    {
                        RestoreToVisibleState();
                    }
                }));
            };
            return icon;
        }

        private void BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();

            MenuItem pause = new MenuItem();
            pause.Header = "暫停自主活動";
            pause.IsCheckable = true;
            pause.IsChecked = _autonomyPaused;
            pause.Click += delegate
            {
                _autonomyPaused = pause.IsChecked;
                if (!_autonomyPaused)
                {
                    ScheduleNextAutonomousAction();
                }
            };
            menu.Items.Add(pause);

            MenuItem topmost = new MenuItem();
            topmost.Header = "永遠顯示在最上層";
            topmost.IsCheckable = true;
            topmost.IsChecked = Topmost;
            topmost.Click += delegate { Topmost = topmost.IsChecked; };
            menu.Items.Add(topmost);

            MenuItem startup = new MenuItem();
            startup.Header = "開機自動啟動";
            startup.IsCheckable = true;
            startup.IsChecked = StartupRegistration.IsEnabled();
            startup.Click += delegate
            {
                try
                {
                    StartupRegistration.SetEnabled(startup.IsChecked);
                }
                catch (Exception ex)
                {
                    startup.IsChecked = !startup.IsChecked;
                    ErrorLog.Write(ex);
                    MessageBox.Show("無法更新開機啟動設定。", _petName,
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            menu.Items.Add(startup);

            MenuItem sizeMenu = new MenuItem();
            sizeMenu.Header = "大小";
            AddSizeItem(sizeMenu, "小", 0.58);
            AddSizeItem(sizeMenu, "中", 0.78);
            AddSizeItem(sizeMenu, "大", 1.02);
            sizeMenu.Items.Add(new Separator());
            MenuItem customSize = new MenuItem();
            customSize.Header = "自訂大小…";
            customSize.Click += delegate { ShowCustomSizeDialog(); };
            sizeMenu.Items.Add(customSize);
            menu.Items.Add(sizeMenu);

            MenuItem musicMenu = new MenuItem();
            musicMenu.Header = "音樂律動";

            MenuItem musicToggle = new MenuItem();
            musicToggle.Header = "獨立音樂點頭模式";
            musicToggle.IsCheckable = true;
            musicToggle.IsChecked = _musicReactiveEnabled;
            musicToggle.Click += delegate
            {
                _musicReactiveEnabled = musicToggle.IsChecked;
                _musicNodElapsed = 1.0;
                ResetHeadTrackingMotion();
                ResetHeadNodMotion();
                if (_musicReactiveEnabled)
                {
                    StartMusicReactiveCapture();
                }
                else
                {
                    _musicAnalyzer.Stop();
                    _musicMotionLevel = 0.0;
                    _musicBeatEnvelope = 0.0;
                }
                SaveCurrentSettings();
            };
            musicMenu.Items.Add(musicToggle);

            MenuItem strengthMenu = new MenuItem();
            strengthMenu.Header = "律動強度";
            AddMusicStrengthItem(strengthMenu, "輕柔", 0.65);
            AddMusicStrengthItem(strengthMenu, "自然", 1.0);
            AddMusicStrengthItem(strengthMenu, "明顯", 1.35);
            musicMenu.Items.Add(strengthMenu);
            if (_hasNod)
            {
                menu.Items.Add(musicMenu);
            }

            if (_assets.Has(AssetCatalog.RunRight) || _assets.Has(AssetCatalog.Sleep))
            {
                menu.Items.Add(new Separator());
            }

            if (_assets.Has(AssetCatalog.RunRight))
            {
                MenuItem run = new MenuItem();
                run.Header = "讓" + _petName + "跑一跑";
                run.Click += delegate { StartManualRun(); };
                menu.Items.Add(run);
            }

            if (_assets.Has(AssetCatalog.Sleep))
            {
                MenuItem sleep = new MenuItem();
                sleep.Header = "讓" + _petName + "睡覺";
                sleep.Click += delegate { StartTimedPose(PetState.Sleeping, AssetCatalog.Sleep, 8.0); };
                menu.Items.Add(sleep);
            }

            menu.Items.Add(new Separator());

            MenuItem exit = new MenuItem();
            exit.Header = "離開";
            exit.Click += delegate { ExitApplication(); };
            menu.Items.Add(exit);

            _stage.ContextMenu = menu;
        }

        private void AddSizeItem(MenuItem parent, string label, double scale)
        {
            MenuItem item = new MenuItem();
            item.Header = label;
            item.Click += delegate
            {
                ApplyPetScale(scale);
                SaveCurrentSettings();
            };
            parent.Items.Add(item);
        }

        private void AddMusicStrengthItem(MenuItem parent, string label, double strength)
        {
            MenuItem item = new MenuItem();
            item.Header = label;
            item.IsCheckable = true;
            item.IsChecked = Math.Abs(_musicReactiveStrength - strength) < 0.01;
            item.Tag = strength;
            item.Click += delegate
            {
                _musicReactiveStrength = strength;
                foreach (object siblingObject in parent.Items)
                {
                    MenuItem sibling = siblingObject as MenuItem;
                    if (sibling != null)
                    {
                        double siblingStrength = Convert.ToDouble(
                            sibling.Tag, CultureInfo.InvariantCulture);
                        sibling.IsChecked = Math.Abs(siblingStrength - strength) < 0.01;
                    }
                }
                SaveCurrentSettings();
            };
            parent.Items.Add(item);
        }

        private void StartMusicReactiveCapture()
        {
            try
            {
                _musicAnalyzer.Start();
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
                _trayIcon.ShowBalloonTip(
                    3500,
                    _petName,
                    "目前無法讀取系統音訊，音樂律動會暫停；重新切換開關即可再試。",
                    Forms.ToolTipIcon.Warning);
            }
        }

        private void ShowCustomSizeDialog()
        {
            double originalScale = _petScale;
            try
            {
                using (Forms.Form dialog = new Forms.Form())
                {
                    dialog.Text = "調整" + _petName + "大小";
                    dialog.ClientSize = new Drawing.Size(370, 175);
                    dialog.FormBorderStyle = Forms.FormBorderStyle.FixedDialog;
                    dialog.StartPosition = Forms.FormStartPosition.CenterScreen;
                    dialog.MaximizeBox = false;
                    dialog.MinimizeBox = false;
                    dialog.ShowInTaskbar = false;
                    dialog.TopMost = true;

                    Forms.Label valueLabel = new Forms.Label();
                    valueLabel.AutoSize = false;
                    valueLabel.TextAlign = Drawing.ContentAlignment.MiddleCenter;
                    valueLabel.Location = new Drawing.Point(20, 12);
                    valueLabel.Size = new Drawing.Size(330, 28);
                    dialog.Controls.Add(valueLabel);

                    Forms.TrackBar slider = new Forms.TrackBar();
                    slider.Minimum = 55;
                    slider.Maximum = 115;
                    slider.TickFrequency = 5;
                    slider.SmallChange = 1;
                    slider.LargeChange = 5;
                    slider.Value = (int)Math.Round(originalScale * 100.0);
                    slider.Location = new Drawing.Point(20, 42);
                    slider.Size = new Drawing.Size(330, 55);
                    dialog.Controls.Add(slider);

                    Forms.Label rangeLabel = new Forms.Label();
                    rangeLabel.AutoSize = false;
                    rangeLabel.Text = "55%　　　　　　　　　　　　　　　　115%";
                    rangeLabel.Location = new Drawing.Point(24, 92);
                    rangeLabel.Size = new Drawing.Size(322, 20);
                    dialog.Controls.Add(rangeLabel);

                    Forms.Button okButton = new Forms.Button();
                    okButton.Text = "確定";
                    okButton.DialogResult = Forms.DialogResult.OK;
                    okButton.Location = new Drawing.Point(194, 127);
                    okButton.Size = new Drawing.Size(75, 30);
                    dialog.Controls.Add(okButton);

                    Forms.Button cancelButton = new Forms.Button();
                    cancelButton.Text = "取消";
                    cancelButton.DialogResult = Forms.DialogResult.Cancel;
                    cancelButton.Location = new Drawing.Point(277, 127);
                    cancelButton.Size = new Drawing.Size(75, 30);
                    dialog.Controls.Add(cancelButton);

                    dialog.AcceptButton = okButton;
                    dialog.CancelButton = cancelButton;

                    Action updatePreview = delegate
                    {
                        valueLabel.Text = "目前大小：" +
                            slider.Value.ToString(CultureInfo.InvariantCulture) + "%";
                        ApplyPetScale(slider.Value / 100.0);
                    };
                    slider.ValueChanged += delegate { updatePreview(); };
                    updatePreview();

                    Forms.DialogResult result = dialog.ShowDialog();
                    if (result == Forms.DialogResult.OK)
                    {
                        ApplyPetScale(slider.Value / 100.0);
                        SaveCurrentSettings();
                    }
                    else
                    {
                        ApplyPetScale(originalScale);
                    }
                }
            }
            catch (Exception ex)
            {
                ApplyPetScale(originalScale);
                ErrorLog.Write(ex);
                MessageBox.Show(
                    "無法開啟大小調整視窗，請稍後再試。",
                    _petName,
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void ApplyPetScale(double scale)
        {
            _petScale = Clamp(scale, 0.55, 1.15);
            UpdateStageScale(1.0);
        }

        private Rect DeviceRectangleToWpf(
            Drawing.Rectangle deviceRectangle)
        {
            PresentationSource source = PresentationSource.FromVisual(this);
            if (source == null || source.CompositionTarget == null)
            {
                return SystemParameters.WorkArea;
            }

            Matrix fromDevice =
                source.CompositionTarget.TransformFromDevice;
            Point topLeft = fromDevice.Transform(
                new Point(deviceRectangle.Left, deviceRectangle.Top));
            Point bottomRight = fromDevice.Transform(
                new Point(deviceRectangle.Right, deviceRectangle.Bottom));
            return new Rect(topLeft, bottomRight);
        }

        private Forms.Screen ScreenFromWpfPoint(Point point)
        {
            PresentationSource source = PresentationSource.FromVisual(this);
            if (source == null || source.CompositionTarget == null)
            {
                return Forms.Screen.PrimaryScreen;
            }

            Point devicePoint =
                source.CompositionTarget.TransformToDevice.Transform(point);
            return Forms.Screen.FromPoint(new Drawing.Point(
                (int)Math.Round(devicePoint.X),
                (int)Math.Round(devicePoint.Y)));
        }

        private Rect WorkAreaForWindowPosition(
            double left, double top)
        {
            Point center = new Point(
                left + Width / 2.0,
                top + Height / 2.0);
            Forms.Screen screen = ScreenFromWpfPoint(center);
            return DeviceRectangleToWpf(screen.WorkingArea);
        }

        private static Point ClampPositionToWorkArea(
            double left,
            double top,
            double width,
            double height,
            double workLeft,
            double workTop,
            double workRight,
            double workBottom)
        {
            double maximumLeft = Math.Max(
                workLeft, workRight - width);
            double maximumTop = Math.Max(
                workTop, workBottom - height);
            return new Point(
                Clamp(left, workLeft, maximumLeft),
                Clamp(top, workTop, maximumTop));
        }

        private void ConstrainWindowToCurrentMonitorWorkArea()
        {
            Rect workArea = WorkAreaForWindowPosition(Left, Top);
            ConstrainWindowToWorkArea(workArea);
        }

        private void ConstrainWindowToWorkArea(Rect workArea)
        {
            Point position = ClampPositionToWorkArea(
                Left,
                Top,
                Width,
                Height,
                workArea.Left,
                workArea.Top,
                workArea.Right,
                workArea.Bottom);
            Left = position.X;
            Top = position.Y;
        }

        internal void RestoreToVisibleState()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(
                    new Action(RestoreToVisibleState));
                return;
            }
            if (_isClosing)
            {
                return;
            }

            try
            {
                _singleClickTimer.Stop();
                _pendingDoubleClick = false;
                _isDragging = false;
                if (_stage.IsMouseCaptured)
                {
                    _stage.ReleaseMouseCapture();
                }

                if (IsVisible)
                {
                    Hide();
                }
                Opacity = 1.0;
                WindowState = System.Windows.WindowState.Normal;
                _idleLayer.Visibility = Visibility.Collapsed;
                _poseImage.Visibility = Visibility.Collapsed;
                _bodyImage.Source = null;
                Show();
                SetIdle();

                Forms.Screen cursorScreen = Forms.Screen.FromPoint(
                    Forms.Cursor.Position);
                ConstrainWindowToWorkArea(
                    DeviceRectangleToWpf(cursorScreen.WorkingArea));

                bool restoreTopmost = Topmost;
                if (restoreTopmost)
                {
                    Topmost = false;
                    Topmost = true;
                }
                _stage.UpdateLayout();
                _stage.InvalidateVisual();
                InvalidateVisual();
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
            }
        }

        private void SaveCurrentSettings()
        {
            _settings.Left = Left;
            _settings.Top = Top;
            _settings.Scale = _petScale;
            _settings.Topmost = Topmost;
            _settings.AutonomyPaused = _autonomyPaused;
            if (_hasNod)
            {
                // 沒有點頭圖的圖包不覆寫使用者原本的音樂律動偏好。
                _settings.MusicReactiveEnabled = _musicReactiveEnabled;
            }
            _settings.MusicReactiveStrength = _musicReactiveStrength;
            _settings.Save();
        }

        private void StageMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
            {
                return;
            }

            _dragStartCursor = Forms.Cursor.Position;
            _dragStartLeft = Left;
            _dragStartTop = Top;
            _isDragging = false;
            _pendingDoubleClick = e.ClickCount >= 2;
            if (_pendingDoubleClick)
            {
                _singleClickTimer.Stop();
            }
            _stage.CaptureMouse();
            e.Handled = true;
        }

        private void StageMouseMove(object sender, MouseEventArgs e)
        {
            if (!_stage.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Drawing.Point current = Forms.Cursor.Position;
            double dx = current.X - _dragStartCursor.X;
            double dy = current.Y - _dragStartCursor.Y;
            if (!_isDragging && Math.Sqrt(dx * dx + dy * dy) > 5.0)
            {
                _isDragging = true;
                _state = PetState.Dragging;
                _singleClickTimer.Stop();
            }

            if (_isDragging)
            {
                Left = _dragStartLeft + dx;
                Top = _dragStartTop + dy;
            }
            e.Handled = true;
        }

        private void StageMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
            {
                return;
            }

            if (_stage.IsMouseCaptured)
            {
                _stage.ReleaseMouseCapture();
            }

            if (_isDragging)
            {
                _isDragging = false;
                SetIdle();
                ScheduleNextAutonomousAction();
            }
            else if (e.ClickCount >= 2 || _pendingDoubleClick)
            {
                _singleClickTimer.Stop();
                _pendingDoubleClick = false;
                TriggerClickReaction();
            }
            else
            {
                _pendingDoubleClick = false;
                _singleClickTimer.Stop();
                _singleClickTimer.Start();
            }
            e.Handled = true;
        }

        private void TriggerClickReaction()
        {
            List<Action> choices = new List<Action>();
            if (_assets.Has(AssetCatalog.Cuddle))
            {
                choices.Add(delegate { StartTimedPose(PetState.Cuddling, AssetCatalog.Cuddle, 3.2); });
            }
            if (_assets.Has(AssetCatalog.Sit))
            {
                choices.Add(delegate { StartTimedPose(PetState.Sitting, AssetCatalog.Sit, 3.0); });
            }
            if (choices.Count > 0)
            {
                choices[_random.Next(0, choices.Count)]();
            }
        }

        private void FrameTick(object sender, EventArgs e)
        {
            long frameTimestamp = _frameClock.ElapsedTicks;
            double deltaSeconds = _lastFrameTimestamp == 0
                ? 1.0 / 120.0
                : (frameTimestamp - _lastFrameTimestamp) /
                    (double)System.Diagnostics.Stopwatch.Frequency;
            _lastFrameTimestamp = frameTimestamp;
            deltaSeconds = Clamp(deltaSeconds, 0.001, 1.0 / 30.0);

            UpdateHeadAndEyes();
            UpdateBreathing(deltaSeconds);

            if (_state == PetState.Idle)
            {
                if (!_autonomyPaused && DateTime.UtcNow >= _nextAutonomousAction)
                {
                    StartRandomAutonomousAction();
                }
                return;
            }

            if (_state == PetState.Dragging)
            {
                return;
            }

            double elapsed = (DateTime.UtcNow - _stateStarted).TotalSeconds;
            double duration = Math.Max(0.01, _stateDuration.TotalSeconds);
            double progress = Clamp(elapsed / duration, 0.0, 1.0);
            UpdatePoseAnimation(elapsed, progress);

            switch (_state)
            {
                case PetState.Walking:
                case PetState.Running:
                    if (MoveToward(_moveTargetLeft, _moveTargetTop,
                        _state == PetState.Running ? 480.0 : 205.0,
                        _state == PetState.Running ? 1850.0 : 720.0,
                        deltaSeconds))
                    {
                        SetIdle();
                    }
                    break;

                case PetState.Sitting:
                case PetState.Sleeping:
                case PetState.Cuddling:
                    if (progress >= 1.0)
                    {
                        SetIdle();
                    }
                    break;
            }
        }

        private void UpdateHeadAndEyes()
        {
            if (_state != PetState.Idle || _musicReactiveEnabled)
            {
                return;
            }

            Drawing.Point cursor = Forms.Cursor.Position;
            Point local = PointFromScreen(new Point(cursor.X, cursor.Y));
            double centerX = WindowWidth / 2.0;
            double centerY = WindowHeight / 2.0;
            double dx = local.X - centerX;
            double dy = local.Y - centerY;

            double targetX = Clamp(dx / 260.0, -1.0, 1.0);
            double targetY = Clamp(dy / 220.0, -1.0, 1.0);
            _currentHeadX += (targetX - _currentHeadX) * 0.12;
            _currentHeadY += (targetY - _currentHeadY) * 0.12;

            _gazeColumn = QuantizeGazeAxis(
                _currentHeadX, _gazeColumn);
            _gazeRow = QuantizeGazeAxis(
                _currentHeadY, _gazeRow);
            SetGazeFrame(_gazeRow, _gazeColumn);
        }

        private static int QuantizeGazeAxis(
            double value, int currentIndex)
        {
            if (currentIndex == 0)
            {
                return value > -0.18 ? 1 : 0;
            }

            if (currentIndex == 2)
            {
                return value < 0.18 ? 1 : 2;
            }

            if (value < -0.34)
            {
                return 0;
            }

            if (value > 0.34)
            {
                return 2;
            }

            return 1;
        }

        private void SetGazeFrame(int row, int column)
        {
            int safeRow = Math.Max(0, Math.Min(2, row));
            int safeColumn = Math.Max(0, Math.Min(2, column));
            BitmapSource frame =
                _gazeFullFrames[safeRow * 3 + safeColumn];
            if (_bodyImage.Source == frame)
            {
                return;
            }

            SetBodyFrame(frame);
        }

        private void UpdateBreathing(double deltaSeconds)
        {
            double breath = 1.0;
            if (_state == PetState.Idle)
            {
                double seconds = (DateTime.UtcNow - _stateStarted).TotalSeconds;
                double breathWave = Math.Sin(seconds * 2.4);
                double targetMusicLevel = _musicReactiveEnabled && _musicAnalyzer.IsRunning
                    ? _musicAnalyzer.Level
                    : 0.0;
                double response = 1.0 - Math.Exp(
                    -Math.Max(0.001, deltaSeconds) *
                    (targetMusicLevel > _musicMotionLevel ? 12.0 : 5.5));
                _musicMotionLevel +=
                    (targetMusicLevel - _musicMotionLevel) * response;

                if (_musicReactiveEnabled && _musicAnalyzer.ConsumeBeat())
                {
                    _musicBeatEnvelope = 1.0;
                    _musicNodElapsed = 0.0;
                }
                else
                {
                    _musicBeatEnvelope *= Math.Exp(
                        -Math.Max(0.001, deltaSeconds) * 5.4);
                }
                _musicNodElapsed += Math.Max(0.001, deltaSeconds);

                double strength = _musicReactiveStrength;
                const double nodDuration = 0.42;
                double nodProgress = Clamp(
                    _musicNodElapsed / nodDuration, 0.0, 1.0);
                double nodCurve = _musicNodElapsed < nodDuration
                    ? Math.Sin(nodProgress * Math.PI)
                    : 0.0;
                double nodDepth = nodCurve *
                    (0.86 + _musicMotionLevel * 0.14) *
                    (0.92 + _musicBeatEnvelope * 0.08) *
                    strength;

                int nodFrame = 0;
                if (_musicNodElapsed < nodDuration)
                {
                    if (nodProgress <= 0.5)
                    {
                        nodFrame = nodDepth < 0.18 ? 1 :
                            nodDepth < 0.45 ? 2 :
                            nodDepth < 0.72 ? 3 : 4;
                    }
                    else
                    {
                        nodFrame = nodDepth >= 0.72 ? 4 :
                            nodDepth >= 0.45 ? 3 :
                            nodDepth >= 0.20 ? 2 :
                            nodDepth >= 0.06 ? 5 : 1;
                    }
                }
                SetMusicNodFrame(nodFrame);

                breath = 1.0 + breathWave * 0.012;
                _idleBreathScale.ScaleX = 1.0 - breathWave * 0.006;
                _idleBreathScale.ScaleY = 1.0 + breathWave * 0.014;
                _idleSwayRotation.Angle = Math.Sin(seconds * 0.95) * 1.15;
                _idleTranslation.Y = -Math.Max(0.0, breathWave) * 2.2;
            }
            else
            {
                _musicMotionLevel *= Math.Exp(
                    -Math.Max(0.001, deltaSeconds) * 7.0);
                _musicBeatEnvelope = 0.0;
                _musicNodElapsed = 1.0;
                ResetIdleMotion();
                ResetHeadNodMotion();
            }
            UpdateStageScale(breath);
        }

        private void UpdateStageScale(double breath)
        {
            _stageScale.ScaleX = _facingDirection * _petScale * breath;
            _stageScale.ScaleY = _petScale * breath;
        }

        private void UpdatePoseAnimation(double elapsed, double progress)
        {
            ResetPoseMotion();
            double wave;
            double lift;

            switch (_state)
            {
                case PetState.Walking:
                    int walkFrame = (int)Math.Floor(
                        (_stridePhase % (Math.PI * 2.0)) / Math.PI);
                    SetPose(walkFrame == 0 || !_assets.Has(AssetCatalog.StandRight)
                        ? AssetCatalog.WalkRight
                        : AssetCatalog.StandRight);
                    wave = Math.Sin(_stridePhase);
                    lift = Math.Pow(Math.Abs(wave), 1.25);
                    _poseTranslation.Y = -lift * 5.0;
                    _poseRotation.Angle = wave * 1.25 - 1.2;
                    _poseScale.ScaleX = 1.0 + lift * 0.014;
                    _poseScale.ScaleY = 1.0 - lift * 0.009;
                    break;

                case PetState.Running:
                    int runFrame = (int)Math.Floor(
                        (_stridePhase % (Math.PI * 2.0)) / Math.PI);
                    SetPose(runFrame == 0 || !_assets.Has(AssetCatalog.WalkRight)
                        ? AssetCatalog.RunRight
                        : AssetCatalog.WalkRight);
                    wave = Math.Sin(_stridePhase);
                    lift = Math.Pow(Math.Abs(wave), 1.18);
                    double speedRatio = Clamp(_motionSpeed / 560.0, 0.0, 1.0);
                    _poseTranslation.Y = -lift * (5.0 + speedRatio * 5.5);
                    _poseTranslation.X = speedRatio * 3.0;
                    _poseRotation.Angle = wave * 1.45 - speedRatio * 4.2;
                    _poseScale.ScaleX = 1.0 + lift * (0.018 + speedRatio * 0.020);
                    _poseScale.ScaleY = 1.0 - lift * (0.012 + speedRatio * 0.014);
                    break;

                case PetState.Sitting:
                    wave = Math.Sin(elapsed * 2.1);
                    _poseScale.ScaleX = 1.0 - wave * 0.008;
                    _poseScale.ScaleY = 1.0 + wave * 0.014;
                    _poseRotation.Angle = Math.Sin(elapsed * 0.8) * 0.8;
                    break;

                case PetState.Sleeping:
                    wave = Math.Sin(elapsed * 1.35);
                    _poseScale.ScaleX = 1.0 + wave * 0.012;
                    _poseScale.ScaleY = 1.0 - wave * 0.008;
                    _poseTranslation.Y = Math.Max(0.0, wave) * 1.5;
                    break;

                case PetState.Cuddling:
                    wave = Math.Sin(elapsed * 3.8);
                    _poseTranslation.Y = -Math.Abs(wave) * 4.0;
                    _poseRotation.Angle = wave * 1.6;
                    _poseScale.ScaleX = 1.0 + Math.Abs(wave) * 0.018;
                    _poseScale.ScaleY = 1.0 - Math.Abs(wave) * 0.012;
                    break;
            }
        }

        private void ResetIdleMotion()
        {
            _idleBreathScale.ScaleX = 1.0;
            _idleBreathScale.ScaleY = 1.0;
            _idleSwayRotation.Angle = 0.0;
            _idleTranslation.X = 0.0;
            _idleTranslation.Y = 0.0;
        }

        private void ResetHeadTrackingMotion()
        {
            _currentHeadX = 0.0;
            _currentHeadY = 0.0;
            _gazeRow = 1;
            _gazeColumn = 1;
            SetGazeFrame(_gazeRow, _gazeColumn);
        }

        private void ResetHeadNodMotion()
        {
            SetMusicNodFrame(0);
        }

        private void SetMusicNodFrame(int frameIndex)
        {
            int safeIndex = _musicNodFullFrames == null ? 0 : Math.Max(
                0, Math.Min(_musicNodFullFrames.Length, frameIndex));
            if (safeIndex == 0)
            {
                BitmapSource restFrame = _musicReactiveEnabled
                    ? _musicNodFullFrames[_musicNodFullFrames.Length - 1]
                    : _gazeFullFrames[_gazeRow * 3 + _gazeColumn];
                if (_musicNodFrameIndex == safeIndex &&
                    _bodyImage.Source == restFrame)
                {
                    return;
                }

                _musicNodFrameIndex = safeIndex;
                SetBodyFrame(restFrame);
                return;
            }

            if (_musicNodFrameIndex == safeIndex &&
                _bodyImage.Source == _musicNodFullFrames[safeIndex - 1])
            {
                return;
            }

            _musicNodFrameIndex = safeIndex;
            SetBodyFrame(_musicNodFullFrames[safeIndex - 1]);
        }

        private void ResetPoseMotion()
        {
            _poseScale.ScaleX = 1.0;
            _poseScale.ScaleY = 1.0;
            _poseRotation.Angle = 0.0;
            _poseTranslation.X = 0.0;
            _poseTranslation.Y = 0.0;
        }

        private void ScheduleNextAutonomousAction()
        {
            int minimum = _demoMode ? 4 : 50;
            int maximumExclusive = _demoMode ? 9 : 301;
            _nextAutonomousAction = DateTime.UtcNow.AddSeconds(_random.Next(minimum, maximumExclusive));
        }

        private void StartRandomAutonomousAction()
        {
            // 只從這個圖包有圖的動作裡挑；一個都沒有就等下一輪。
            List<Action> choices = new List<Action>();
            if (_assets.Has(AssetCatalog.WalkRight))
            {
                choices.Add(delegate { StartMovement(PetState.Walking); });
            }
            if (_assets.Has(AssetCatalog.RunRight))
            {
                choices.Add(delegate { StartMovement(PetState.Running); });
            }
            if (_assets.Has(AssetCatalog.Sit))
            {
                choices.Add(delegate { StartTimedPose(PetState.Sitting, AssetCatalog.Sit, 4.0); });
            }
            if (_assets.Has(AssetCatalog.Sleep))
            {
                choices.Add(delegate
                {
                    StartTimedPose(PetState.Sleeping, AssetCatalog.Sleep, _demoMode ? 4.0 : 10.0);
                });
            }
            if (_assets.Has(AssetCatalog.Cuddle))
            {
                choices.Add(delegate { StartTimedPose(PetState.Cuddling, AssetCatalog.Cuddle, 3.5); });
            }
            if (choices.Count == 0)
            {
                ScheduleNextAutonomousAction();
                return;
            }
            choices[_random.Next(0, choices.Count)]();
        }

        private void StartMovement(PetState movementState)
        {
            if (_state == PetState.Dragging)
            {
                return;
            }

            Forms.Screen[] screens = Forms.Screen.AllScreens;
            Forms.Screen targetScreen = screens[
                _random.Next(0, screens.Length)];
            Rect workArea = DeviceRectangleToWpf(
                targetScreen.WorkingArea);
            double maximumLeft = Math.Max(
                workArea.Left, workArea.Right - Width);
            double groundTop = Math.Max(
                workArea.Top, workArea.Bottom - Height);

            _moveTargetLeft = workArea.Left +
                _random.NextDouble() *
                Math.Max(0.0, maximumLeft - workArea.Left);
            _moveTargetTop = Clamp(
                groundTop - _random.Next(0, 22),
                workArea.Top,
                groundTop);
            _velocityX = 0.0;
            _velocityY = 0.0;
            _motionSpeed = 0.0;
            SetPose(movementState == PetState.Running ? AssetCatalog.RunRight : AssetCatalog.WalkRight);
            StartState(movementState, 20.0);
        }

        private void StartManualRun()
        {
            if (_state == PetState.Dragging || !_assets.Has(AssetCatalog.RunRight))
            {
                return;
            }

            if (!IsVisible)
            {
                Show();
            }
            StartMovement(PetState.Running);
        }

        private void StartTimedPose(PetState state, string assetName, double seconds)
        {
            if (_state == PetState.Dragging)
            {
                return;
            }
            SetPose(assetName);
            StartState(state, seconds);
        }

        private bool MoveToward(
            double targetLeft,
            double targetTop,
            double maximumSpeed,
            double acceleration,
            double deltaSeconds)
        {
            double dx = targetLeft - Left;
            double dy = targetTop - Top;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance <= 1.5)
            {
                Left = targetLeft;
                Top = targetTop;
                _velocityX = 0.0;
                _velocityY = 0.0;
                _motionSpeed = 0.0;
                return true;
            }

            double arrivalRadius = Math.Max(75.0, maximumSpeed * 0.28);
            double desiredSpeed = maximumSpeed *
                Math.Min(1.0, Math.Sqrt(distance / arrivalRadius));
            double desiredVelocityX = dx / distance * desiredSpeed;
            double desiredVelocityY = dy / distance * desiredSpeed;
            double velocityChangeX = desiredVelocityX - _velocityX;
            double velocityChangeY = desiredVelocityY - _velocityY;
            double velocityChange = Math.Sqrt(
                velocityChangeX * velocityChangeX +
                velocityChangeY * velocityChangeY);
            double maximumVelocityChange = acceleration * deltaSeconds;
            if (velocityChange > maximumVelocityChange && velocityChange > 0.0)
            {
                double velocityScale = maximumVelocityChange / velocityChange;
                velocityChangeX *= velocityScale;
                velocityChangeY *= velocityScale;
            }

            _velocityX += velocityChangeX;
            _velocityY += velocityChangeY;
            _motionSpeed = Math.Sqrt(
                _velocityX * _velocityX + _velocityY * _velocityY);
            double stepX = _velocityX * deltaSeconds;
            double stepY = _velocityY * deltaSeconds;
            double stepDistance = Math.Sqrt(stepX * stepX + stepY * stepY);
            if (stepDistance >= distance)
            {
                Left = targetLeft;
                Top = targetTop;
                _velocityX = 0.0;
                _velocityY = 0.0;
                _motionSpeed = 0.0;
                return true;
            }

            if (Math.Abs(_velocityX) > 1.0)
            {
                // SetPose has already mirrored the right-facing pack sprites so
                // they face left here. Mirror the stage only when travelling
                // right so the nose leads the movement.
                _facingDirection = _velocityX < 0.0 ? 1 : -1;
            }
            UpdateStageScale(1.0);
            Left += stepX;
            Top += stepY;
            double strideFrequency = 7.0 +
                Clamp(_motionSpeed / Math.Max(1.0, maximumSpeed), 0.0, 1.0) * 10.5;
            _stridePhase += strideFrequency * deltaSeconds;
            return false;
        }

        private void StartState(PetState state, double seconds)
        {
            _state = state;
            _stateStarted = DateTime.UtcNow;
            _stateDuration = TimeSpan.FromSeconds(seconds);
        }

        private void SetIdle()
        {
            _facingDirection = 1;
            _idleLayer.Visibility = Visibility.Visible;
            _poseImage.Visibility = Visibility.Collapsed;
            _currentPoseAsset = null;
            _velocityX = 0.0;
            _velocityY = 0.0;
            _motionSpeed = 0.0;
            _stridePhase = 0.0;
            ResetHeadTrackingMotion();
            ResetIdleMotion();
            ResetHeadNodMotion();
            ResetPoseMotion();
            StartState(PetState.Idle, 86400.0);
            UpdateStageScale(1.0);
            ConstrainWindowToCurrentMonitorWorkArea();
            ScheduleNextAutonomousAction();
        }

        private void SetPose(string assetName)
        {
            if (string.Equals(_currentPoseAsset, assetName,
                StringComparison.OrdinalIgnoreCase) &&
                _poseImage.Visibility == Visibility.Visible)
            {
                return;
            }

            BitmapSource image = _assets.Get(assetName);
            _idleLayer.Visibility = Visibility.Collapsed;
            _poseImage.Source = image;
            PlaceOnStage(_poseImage, image);
            _poseMirror.ScaleX = assetName.EndsWith("-right.png", StringComparison.OrdinalIgnoreCase)
                ? -1.0
                : 1.0;
            ResetPoseMotion();
            _poseImage.Visibility = Visibility.Visible;
            _currentPoseAsset = assetName;
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }

    internal sealed class PetSettings
    {
        public double Left = double.NaN;
        public double Top = double.NaN;
        public double Scale = 0.78;
        public bool Topmost = true;
        public bool AutonomyPaused;
        public bool MusicReactiveEnabled;
        public double MusicReactiveStrength = 1.0;

        private static string SettingsDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "DesktopPetPlayer");
            }
        }

        private static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, "settings.ini"); }
        }

        public static PetSettings Load()
        {
            PetSettings settings = new PetSettings();
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return settings;
                }

                foreach (string rawLine in File.ReadAllLines(SettingsPath))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    int separator = line.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, separator).Trim();
                    string value = line.Substring(separator + 1).Trim();
                    double number;
                    bool flag;
                    if (key == "left" && double.TryParse(value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out number))
                    {
                        settings.Left = number;
                    }
                    else if (key == "top" && double.TryParse(value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out number))
                    {
                        settings.Top = number;
                    }
                    else if (key == "scale" && double.TryParse(value, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out number))
                    {
                        settings.Scale = number;
                    }
                    else if (key == "topmost" && bool.TryParse(value, out flag))
                    {
                        settings.Topmost = flag;
                    }
                    else if (key == "autonomyPaused" && bool.TryParse(value, out flag))
                    {
                        settings.AutonomyPaused = flag;
                    }
                    // 1.0 的鍵是 musicReactiveEnabled，當時預設開而且每次結束都會寫入，
                    // 不代表使用者選過。換鍵名讓升級上來的人也回到預設關閉。
                    else if (key == "musicReactiveOptIn" && bool.TryParse(value, out flag))
                    {
                        settings.MusicReactiveEnabled = flag;
                    }
                    else if (key == "musicReactiveStrength" && double.TryParse(
                        value, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                    {
                        settings.MusicReactiveStrength = number;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
            }
            return settings;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                string[] lines =
                {
                    "left=" + Left.ToString(CultureInfo.InvariantCulture),
                    "top=" + Top.ToString(CultureInfo.InvariantCulture),
                    "scale=" + Scale.ToString(CultureInfo.InvariantCulture),
                    "topmost=" + Topmost.ToString(CultureInfo.InvariantCulture),
                    "autonomyPaused=" + AutonomyPaused.ToString(CultureInfo.InvariantCulture),
                    "musicReactiveOptIn=" +
                        MusicReactiveEnabled.ToString(CultureInfo.InvariantCulture),
                    "musicReactiveStrength=" +
                        MusicReactiveStrength.ToString(CultureInfo.InvariantCulture)
                };
                File.WriteAllLines(SettingsPath, lines);
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
            }
        }
    }

    internal static class StartupRegistration
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "DesktopPetPlayer";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    string value = key == null ? null : key.GetValue(ValueName) as string;
                    return string.Equals(value, QuotedExecutablePath(), StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
                return false;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null)
                {
                    throw new InvalidOperationException("無法開啟目前使用者的 Run 登錄機碼。");
                }
                if (enabled)
                {
                    key.SetValue(ValueName, QuotedExecutablePath(), RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }

        private static string QuotedExecutablePath()
        {
            string command = "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"";
            if (!string.IsNullOrEmpty(Program.PetArgument))
            {
                command += " --pet \"" + Program.PetArgument + "\"";
            }
            return command;
        }
    }

    internal static class ErrorLog
    {
        // 給使用者看的位置，不含使用者名稱。
        public const string DisplayPath = @"%LOCALAPPDATA%\DesktopPetPlayer\error.log";
        private const long MaxLogBytes = 1024L * 1024;

        public static string LogPath
        {
            get
            {
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DesktopPetPlayer");
                return Path.Combine(directory, "error.log");
            }
        }

        public static void Write(Exception exception)
        {
            try
            {
                string directory = Path.GetDirectoryName(LogPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                FileInfo existing = new FileInfo(LogPath);
                if (existing.Exists && existing.Length > MaxLogBytes)
                {
                    existing.Delete();
                }
                File.AppendAllText(LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                    Environment.NewLine + exception + Environment.NewLine + Environment.NewLine);
            }
            catch
            {
                // Logging must never crash the desktop pet.
            }
        }
    }
}
