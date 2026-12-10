using GalaSoft.MvvmLight.Threading;
using System;
using System.Buffers.Text;
using System.IO;
using System.Resources;
using System.Threading;
using System.Threading.Tasks;
using System.Web.UI;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using vMixControllerSkin.Localization;

namespace vMixController
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        NLog.Logger _logger = NLog.LogManager.GetCurrentClassLogger();

        static DateTime _compile = new DateTime(2016, 6, 30);

        public static byte[] RenderToByteArray(FrameworkElement element, double dpi = 96)
        {
            // Measure and arrange the element
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            element.Arrange(new Rect(element.DesiredSize));

            // Check for valid dimensions
            int width = (int)element.ActualWidth;
            int height = (int)element.ActualHeight;

            if (width <= 0 || height <= 0)
                return null;

            // Create the render target
            RenderTargetBitmap renderBitmap = new RenderTargetBitmap(
                width,
                height,
                dpi,
                dpi,
                PixelFormats.Pbgra32);

            // Render the element
            renderBitmap.Render(element);

            // Encode as PNG (you can change to JpegBitmapEncoder if needed)
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(renderBitmap));

            // Save to memory stream
            using (MemoryStream stream = new MemoryStream())
            {
                encoder.Save(stream);
                return stream.ToArray();
            }
        }

        public static SplashScreenGdip.SplashScreen SplashScreen;
        static MemoryStream _splashImage = new MemoryStream();
        static App()
        {
            DispatcherHelper.Initialize();
            _splashImage = new MemoryStream();
            var buffer = RenderToByteArray(new UTCSplashScreen());
            _splashImage.Write(buffer, 0, buffer.Length);
            var ss = new SplashScreenGdip.SplashScreen(400, _splashImage);
            SplashScreen = ss;
            ss.Closed += Ss_Closed;
            _ = Task.Run(() => ss.Run());

            //var e = (UIElement)Activator.CreateInstance(typeof(UTCSplashScreen));
        }

        private static void Ss_Closed(object sender, EventArgs e)
        {
            // Activate the main window after the splash screen closes, so the app
            // comes to the foreground and receives focus on startup.
            // The original while(!activated) loop retried forever: when the process
            // is not in the foreground, Window.Activate() keeps returning false and
            // makes Windows flash the taskbar button, causing endless blinking.
            // Retry a bounded number of times until the main window is ready, then
            // activate once - preserving the original intent without the infinite loop.
            _ = Task.Run(() =>
            {
                const int MaxAttempts = 20; // Wait at most ~1s (20 × 50ms)
                for (int attempt = 0; attempt < MaxAttempts; attempt++)
                {
                    bool done = Application.Current.Dispatcher.Invoke(() =>
                    {
                        var window = Application.Current?.MainWindow;
                        if (window == null || !window.IsLoaded)
                            return false; // Main window not ready yet

                        // Window is ready: activate once and stop. Do not retry on a
                        // false return from Activate(), or a background process would
                        // keep flashing the taskbar button.
                        window.Activate();
                        window.Focus();
                        return true;
                    });

                    if (done)
                        break;

                    Thread.Sleep(50);
                }
            });
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            LocalizationManager.Instance.InitializeFromSettings();
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            AppDomain.CurrentDomain.FirstChanceException += CurrentDomain_FirstChanceException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
            this.DispatcherUnhandledException += Current_DispatcherUnhandledException;

            base.OnStartup(e);
        }

        private void CurrentDomain_FirstChanceException(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (e.Exception.Source != "mscorlib")
                _logger.Error(e.Exception, "First Chance exception.");
        }

        private void Current_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            _logger.Error(e.Exception, "Dispatcher unhandled exception.");
        }

        private void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            _logger.Error(e.Exception, "Unobserved task exception.");

        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {

            _logger.Error((Exception)e.ExceptionObject, "Current domain unhandled exception.");
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            foreach (var item in e.Args)
            {
                if (Path.GetExtension(item) == ".vmc")
                {
                    App.Current.Resources["CommandLine"] = item;
                    break;
                }
            }

        }
    }
}
