//#define OBJECTDEPENDENCY
using GalaSoft.MvvmLight.CommandWpf;
using GalaSoft.MvvmLight.Messaging;
using NCalc;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;
using System.Xml.Serialization;
using vMixAPI;
using vMixController.Classes;
using vMixController.Classes.Scripting;
using vMixController.Messages;
using vMixController.ViewModel;

namespace vMixController.Widgets
{

    [Serializable]
    public class vMixControlNewButton : vMixControl
    {
        public override bool IsResizeableVertical => true;

        static XmlDocument _latestDocument;

        Regex _isExpression = new Regex(@"([\+|\-])\=(\d+\.?\d*)");
        const string VARIABLEPREFIX = "_var";
        const string parameterName = "P";
        object parameterValue = null;
        [NonSerialized]
        private ScriptExecutionChainToken _executionChainToken = null;
        Stack<bool?> _conditions = new Stack<bool?>();
        [NonSerialized]
        CultureInfo _culture;
        [NonSerialized]
        private CancellationTokenSource _executionCts;
        [NonSerialized]
        private Task _currentExecutionTask;


        [NonSerialized]
        Dictionary<string, string> _trackedValues = new Dictionary<string, string>();

        [NonSerialized]
        DateTime _previousQuery = DateTime.Now;
        [NonSerialized]
        static DateTime _previousInternalStateUpdating = DateTime.Now;
        [NonSerialized]
        int _lastHandledStateRecalcVersion = -1;

        private bool _hasScriptErrors = false;

        /// <summary>
        /// Sets and gets the HasScriptErrors property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        [XmlIgnore]
        public bool HasScriptErrors
        {
            get
            {
                return _hasScriptErrors;
            }

            set
            {
                if (_hasScriptErrors == value)
                {
                    return;
                }

                _hasScriptErrors = value;
                RaisePropertyChanged(nameof(HasScriptErrors));
            }
        }

        private bool _potentialLoopWarning = false;
        /// <summary>
        /// Sets and gets the HasScriptErrors property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        [XmlIgnore]
        public bool PotentialLoopWarning
        {
            get
            {
                return _potentialLoopWarning;
            }

            set
            {
                if (_potentialLoopWarning == value)
                {
                    return;
                }

                _potentialLoopWarning = value;
                RaisePropertyChanged(nameof(PotentialLoopWarning));
            }
        }

        private string _potentialLoopParticipants = string.Empty;
        [XmlIgnore]
        public string PotentialLoopParticipants
        {
            get => _potentialLoopParticipants;
            set
            {
                if (_potentialLoopParticipants == value)
                    return;

                _potentialLoopParticipants = value;
                RaisePropertyChanged(nameof(PotentialLoopParticipants));
            }
        }

        private bool _isPropertiesEditing;

        [XmlIgnore]
        public override State State
        {
            get
            {
                return base.State;
            }

            set
            {
                base.State = value;
            }
        }

        private string _log = "";

        /// <summary>
        /// Sets and gets the Log property.
        /// Changes to that property's value raise the PropertyChanged event. 
        [XmlIgnore]
        public string Log
        {
            get
            {
                return _log.TrimStart();
            }

            set
            {
                if (_log == value)
                {
                    return;
                }

                _log = value;
                RaisePropertyChanged(nameof(Log));
            }
        }

        private void AddLog(string s, params object[] p)
        {
            Log += "\r\n" + string.Format(s, p);
        }

        private void ClearLog()
        {
            Log = "";
        }


        [NonSerialized]
        private Color _blinkBorderColor = ViewModel.vMixWidgetSettingsViewModel.Colors[0].B;

        /// <summary>
        /// Sets and gets the BorderColor property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        [XmlIgnore]
        public Color BlinkBorderColor
        {
            get
            {
                return _blinkBorderColor;
            }

            set
            {
                if (_blinkBorderColor == value)
                {
                    return;
                }

                _blinkBorderColor = value;
                RaisePropertyChanged(nameof(BlinkBorderColor));
            }
        }

        public override string Type
        {
            get
            {
                return "Button";
            }
        }

        private ObservableCollection<vMixControlNewButtonCommand> _commands = new ObservableCollection<vMixControlNewButtonCommand>();

        /// <summary>
        /// Sets and gets the Actions property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        public ObservableCollection<vMixControlNewButtonCommand> Commands
        {
            get
            {
                return _commands;
            }

            set
            {
                if (_commands == value)
                {
                    return;
                }

                _commands = value;
                RaisePropertyChanged(nameof(Commands));
            }
        }

        private bool _autoStart = false;

        /// <summary>
        /// Sets and gets the AutoStart property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        public bool AutoStart
        {
            get
            {
                return _autoStart;
            }

            set
            {
                if (_autoStart == value)
                {
                    return;
                }

                _autoStart = value;
                RaisePropertyChanged(nameof(AutoStart));
            }
        }

        private bool _enabled = true;

        /// <summary>
        /// Sets and gets the Enabled property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        [XmlIgnore]
        public bool Enabled
        {
            get
            {
                return _enabled;
            }

            set
            {
                if (_enabled == value)
                {
                    return;
                }

                _enabled = value;
                RaisePropertyChanged(nameof(Enabled));
            }
        }

        private bool _active = false;

        /// <summary>
        /// Sets and gets the Active property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        [XmlIgnore]
        public bool Active
        {
            get
            {
                return _active;
            }

            set
            {
                /*if (_active == value)
                {
                    return;
                }*/

                if (Style == Constants.BUTTON_STYLE_MOMENTARY)
                    IsPushed = value;

                _active = value;
                RaisePropertyChanged(nameof(Active));
            }
        }

        private bool _isStateDependent = false;

        /// <summary>
        /// Sets and gets the IsStateDependent property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        public bool IsStateDependent
        {
            get
            {
                return _isStateDependent;
            }

            set
            {
                if (_isStateDependent == value)
                {
                    return;
                }

                _isStateDependent = value;
                RaisePropertyChanged(nameof(IsStateDependent));
            }
        }

        private bool _isColorized = false;

        /// <summary>
        /// Sets and gets the IsColorized property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        public bool IsColorized
        {
            get
            {
                return _isColorized;
            }

            set
            {
                if (_isColorized == value)
                {
                    return;
                }

                _isColorized = value;
                RaisePropertyChanged(nameof(IsColorized));
            }
        }

        private string _image = "";

        /// <summary>
        /// Sets and gets the Image property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        public string Image
        {
            get
            {
                return _image;
            }

            set
            {
                if (_image == value)
                {
                    return;
                }

                _image = value;
                RaisePropertyChanged(nameof(Image));
            }
        }

        private int _imageMax = 1;

        /// <summary>
        /// Sets and gets the ImageMax property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        [XmlElement(ElementName = "ImageMax")]
        public int ImageType
        {
            get
            {
                return _imageMax;
            }

            set
            {
                if (_imageMax == value)
                {
                    return;
                }

                _imageMax = value;
                RaisePropertyChanged(nameof(ImageType));
            }
        }

        private int _imageNumber = 0;

        /// <summary>
        /// Sets and gets the ImageNumber property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        public int ImageNumber
        {
            get
            {
                return _imageNumber;
            }

            set
            {
                if (_imageNumber == value)
                {
                    return;
                }

                _imageNumber = value;
                RaisePropertyChanged(nameof(ImageNumber));
            }
        }


        [NonSerialized]
        private ConcurrentDictionary<int, object> _variables = new ConcurrentDictionary<int, object>();
        [NonSerialized]
        private Dictionary<string, object> _globalVariablesSnapshot = new Dictionary<string, object>(StringComparer.Ordinal);

        /// <summary>
        /// Sets and gets the Variables property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        [XmlIgnore]
        public ConcurrentDictionary<int, object> Variables
        {
            get
            {
                return _variables;
            }

            set
            {
                if (_variables == value)
                {
                    return;
                }

                _variables = value;
                RaisePropertyChanged(nameof(Variables));
            }
        }

        private bool _isPushed = false;

        /// <summary>
        /// Sets and gets the IsPushed property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        public bool IsPushed
        {
            get
            {
                return _isPushed;
            }

            set
            {
                if (_isPushed == value)
                {
                    return;
                }

                if (_imageMax == 2 && value)
                    ImageNumber = 1;
                if (!value)
                    ImageNumber = 0;

                _isPushed = value;
                RaisePropertyChanged(nameof(IsPushed));
            }
        }

        private string _style = Constants.BUTTON_STYLE_MOMENTARY;

        /// <summary>
        /// Sets and gets the Style property.
        /// Changes to that property's value raise the PropertyChanged event. 
        /// </summary>
        public string Style
        {
            get
            {
                return _style;
            }

            set
            {
                if (_style == value)
                {
                    return;
                }

                _style = value;
                RaisePropertyChanged(nameof(Style));
            }
        }

        [NonSerialized]
        private RelayCommand _executeScriptCommand;

        /// <summary>
        /// Gets the ExecuteScriptCommand.
        /// </summary>
        [XmlIgnore]
        public RelayCommand ExecuteScriptCommand
        {
            get
            {
                return _executeScriptCommand
                    ?? (_executeScriptCommand = new RelayCommand(async () => // Make it async
                    {
                        if (Style == Constants.BUTTON_STYLE_MOMENTARY)
                            Enabled = false; // Enabled handles Dispatcher.Invoke

                        // Cancel any existing execution
                        if (_currentExecutionTask != null && !_currentExecutionTask.IsCompleted)
                        {
                            _executionCts?.Cancel();
                            try
                            {
                                await _currentExecutionTask; // Wait for it to finish cancelling
                            }
                            catch (OperationCanceledException)
                            {
                                // Expected exception
                            }
                            catch (Exception)
                            {
                                // Assuming _logger is available. If not, replace with Console.WriteLine or similar.
                                //_logger.Error(ex, "Error while waiting for previous script to cancel.");
                            }
                        }

                        _executionCts = new CancellationTokenSource(); // Create a new CTS for the new execution
                        _currentExecutionTask = ExecuteScriptAsync(State, _executionCts.Token); // Start the new task
                    }));
            }
        }

        private async Task ExecuteScriptAsync(State state, CancellationToken cancellationToken)
        {
            ClearLog();
            var previousChain = ScriptExecutionDispatchRuntime.Push(_executionChainToken ?? ScriptExecutionDispatchRuntime.CurrentChain);
            BlinkBorderColor = Colors.Lime;

            try
            {
                await Task.Run(() => ExecutionThread((object)state, cancellationToken), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                AddLog("Script execution cancelled.");
            }
            catch (Exception ex)
            {
                AddLog($"Script execution error: {ex.Message}");
            }
            finally
            {
                ScriptExecutionDispatchRuntime.Pop(previousChain);
                _executionChainToken = null;
                BlinkBorderColor = BorderColor; // BlinkBorderColor handles Dispatcher.Invoke
                Enabled = true; // Enabled handles Dispatcher.Invoke
                _trackedValues.Clear();
                _conditions.Clear();
                _previousQuery = _previousQuery.AddMilliseconds(-ShadowUpdatePollTime.TotalMilliseconds * 2);
                XmlDocumentMessenger.RequestImmediateUpdateWithForcedStateRecalc();

                _executionCts?.Dispose();
                _executionCts = null;
            }
        }

        [NonSerialized]
        private RelayCommand<object> _executePushOn;

        /// <summary>
        /// Gets the ExecutePushOn.
        /// </summary>
        public RelayCommand<object> ExecutePushOn
        {
            get
            {
                return _executePushOn
                    ?? (_executePushOn = new RelayCommand<object>(
                    (p) =>
                    {
                        // P0-2 (Issue #76): suppress mouse events promoted from touch to fix double-triggered touch buttons.
                        // The button template binds both TouchDown/TouchUp and PreviewMouseLeftButtonDown/Up, and nothing in
                        // this repo marks touch as Handled, so WPF promotes every touch into a full mouse event (including the
                        // Preview tunnel phase) and one physical touch executes twice (Toggle does not flip, scripts run twice).
                        // Assumption: the button always receives its own TouchDown/TouchUp (the ancestor MainScrollViewer only
                        // listens in and never sets Handled). If touch events ever start being marked Handled elsewhere, this
                        // guard would disable the button entirely; in that case switch to a de-duplicating implementation that
                        // suppresses promoted mouse events only after touch has fired.
                        // The check requires TabletDevice.Type == Touch: a pen press raises only StylusDown and never TouchDown,
                        // and its only entry point is this promoted mouse path, so testing StylusDevice != null alone would break pens.
                        //MouseEventArgs

                        switch (Style)
                        {
                            case Constants.BUTTON_STYLE_PRESS:
                                IsPushed = true;
                                ExecuteScriptCommand.Execute(null);
                                break;
                            case Constants.BUTTON_STYLE_MOMENTARY: if (!IsStateDependent) IsPushed = true; break;
                            case Constants.BUTTON_STYLE_TOGGLE:
                                IsPushed = !IsPushed;
                                ExecuteScriptCommand.Execute(null);
                                break;
                        }
                        //p.Handled = true;

                    }));
            }
        }

        [NonSerialized]
        private RelayCommand<object> _executePushOff;

        /// <summary>
        /// Gets the ExecutePushOff.
        /// </summary>
        public RelayCommand<object> ExecutePushOff
        {
            get
            {
                return _executePushOff
                    ?? (_executePushOff = new RelayCommand<object>(
                    (p) =>
                    {
                        // P0-2 (Issue #76): same as ExecutePushOn - suppress mouse events promoted from touch, see the note above.
                        if (p is MouseButtonEventArgs mbe && mbe.StylusDevice?.TabletDevice?.Type == TabletDeviceType.Touch) return;
                        Mouse.Capture(null);
                        switch (Style)
                        {
                            case Constants.BUTTON_STYLE_PRESS:
                                IsPushed = false;
                                ExecuteScriptCommand.Execute(null);
                                break;
                            case Constants.BUTTON_STYLE_MOMENTARY:
                                if (!IsStateDependent) IsPushed = false;
                                ExecuteScriptCommand.Execute(null);
                                break;
                            case Constants.BUTTON_STYLE_TOGGLE: break;
                        }
                        //p.Handled = true;

                    }));
            }
        }

        [NonSerialized]
        private RelayCommand _stopScriptCommand;

        /// <summary>
        /// Gets the StopScriptCommand.
        /// </summary>
        [XmlIgnore]
        public RelayCommand StopScriptCommand
        {
            get
            {
                return _stopScriptCommand
                    ?? (_stopScriptCommand = new RelayCommand(
                    () =>
                    {
                        _executionCts?.Cancel();

                        BlinkBorderColor = BorderColor;

                        _trackedValues.Clear();
                        _conditions.Clear();
                        Enabled = true;
                    }));
            }
        }

        public vMixControlNewButton()
        {
            _enabled = true;
            _culture = new CultureInfo(CultureInfo.InvariantCulture.Name);
            _culture.NumberFormat.NumberDecimalDigits = 5;
            _culture.NumberFormat.CurrencyDecimalDigits = 5;

            XmlDocumentMessenger.OnDocumentDownloaded += OnXmlDocumentDownloaded;
        }

        private void PopulateVariables(NCalc.SafeExpression exp)
        {
            foreach (var item in _variables)
                exp.Parameters.Add(string.Format("{0}{1}", VARIABLEPREFIX, item.Key), Utils.NormalizeParameterValue(item.Value));

            _globalVariablesSnapshot = CaptureGlobalVariablesSnapshot();

            var globals = _globalVariablesSnapshot;
            if (globals != null)
            {
                foreach (var item in globals)
                {
                    if (!exp.Parameters.ContainsKey(item.Key))
                        exp.Parameters.Add(item.Key, Utils.NormalizeParameterValue(item.Value));
                }
            }
            exp.Parameters.Add(parameterName, Utils.NormalizeParameterValue(parameterValue));
        }

        private Dictionary<string, object> CaptureGlobalVariablesSnapshot()
        {
            /*var snapshot = new Dictionary<string, object>(StringComparer.Ordinal);

            var cachedVariables = ((ViewModelLocator)App.Current.FindResource("Locator"))?.GlobalSettings?.Variables;
            if (cachedVariables == null)
                return snapshot;

            foreach (var item in cachedVariables)
                snapshot[item.A] = item.B;

            return snapshot;*/
            return GlobalVariablesViewModel.GetVariablesSnapshot();
        }

        private void ExpressionEvaluateFunction(string name, FunctionArgs args)
        {
            var p = args.EvaluateParameters();
            //args.HasResult = false;
            switch (name)
            {
                case "_":
                    if (p.Length > 0)
                    {
                        //args.HasResult = true;
                        if (_isStateDependent && _internalState != null)
                            args.Result = GetValueByPath(_internalState, p[0].ToString());
                        else
                            args.Result = Dispatcher.Invoke<object>(() => GetValueByPath(State, p[0].ToString()));
                    }
                    break;
                case "expandvariables":
                    if (p.Length > 0)
                    {
                        //args.HasResult = true;
                        args.Result = Environment.ExpandEnvironmentVariables(p[0].ToString());
                    }
                    break;
                //string functions
                case "split":
                    if (p.Length > 1 && p[0] is string && p[1] is string)
                    {
                        //args.HasResult = true;
                        args.Result = ((string)p[0]).Split(new string[] { (string)p[1] }, StringSplitOptions.RemoveEmptyEntries);
                    }
                    break;
                case "trim":
                    if (p.Length > 0 && p[0] is string)
                    {
                        //args.HasResult = true;
                        args.Result = ((string)p[0]).Trim();
                    }
                    break;
                //vMix functions
                case "xpath":
                    if (_latestDocument != null)
                    {
                        //args.HasResult = true;
                        if (p.Length > 0 && p[0] is string par)
                        {
                            var node = _latestDocument.SelectSingleNode(par);
                            if (node != null)
                                args.Result = node is XmlAttribute ? node.Value : node.InnerText;
                            else
                                args.Result = "XmlNode Not Found!";
                        }
                    }
                    //state.SendFunction(string.Format(cmd.Action.FormatString, cmd.InputKey, CalculateExpression<int>(cmd.Parameter), Dispatcher.Invoke(() => CalculateObjectParameter(cmd)), CalculateExpression<int>(cmd.Parameter) - 1, input.HasValue ? input.Value : 0), false);
                    break;
                //array functions
                case "getvalue":
                    if (p.Length > 1 && p[0] is Array && p[1] is int)
                    {
                        //args.HasResult = true;
                        args.Result = ((Array)p[0]).GetValue((int)p[1]);
                    }
                    break;
            }
        }

        private void OnXmlDocumentDownloaded(XmlDocument doc, DateTime timestamp)
        {
            var stateRecalcVersion = XmlDocumentMessenger.StateRecalcVersion;
            var forceStateRecalc = stateRecalcVersion != _lastHandledStateRecalcVersion;
            if (forceStateRecalc)
                _lastHandledStateRecalcVersion = stateRecalcVersion;

            if (!_isPropertiesEditing && IsStateDependent && (forceStateRecalc || (timestamp - _previousQuery).TotalMilliseconds >= ShadowUpdatePollTime.TotalMilliseconds))
            {
                var eventTimestampTicksUtc = timestamp.ToUniversalTime().Ticks;
                _globalVariablesSnapshot = CaptureGlobalVariablesSnapshot();
                var schedulerKey = string.Format("new-button-state:{0}", WidgetId);
                UpdateScheduler.ScheduleLatest(schedulerKey, () =>
                {

                    try
                    {
                        _latestDocument = doc;
                        var globals = _globalVariablesSnapshot;
                        var result = _commands.CalculateStateDependency(doc, (inputKey) =>
                        {
                            if (inputKey == null) return "NOINPUT";
                            if (globals != null && globals.TryGetValue(inputKey, out var value) && value != null)
                                return value.ToString();
                            return inputKey;
                        }, PopulateVariables, ExpressionEvaluateFunction);
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (eventTimestampTicksUtc < XmlDocumentMessenger.LastDocumentTimestampTicksUtc)
                                return;
                            Active = result.IsStateDependent;
                            HasScriptErrors = result.HasErrors;
                        }));

                    }
                    catch (Exception e)
                    {
                        _logger.Error(e, "Error while checking state dependency!");
                    }
                });

                if ((timestamp - _previousInternalStateUpdating).TotalMilliseconds >= ShadowUpdatePollTime.TotalMilliseconds)
                {
                    _internalState?.UpdateAsync();
                    _previousInternalStateUpdating = timestamp;
                }

                _previousQuery = timestamp;
            }
        }

        public override Hotkey[] GetHotkeys()
        {
            return new Classes.Hotkey[] {
                new Classes.Hotkey { Name = "Execute" },
                new Classes.Hotkey { Name = "Reset" },
                new Classes.Hotkey { Name = "Clear Variables" },
                new Classes.Hotkey { Name = "Press" },
                new Classes.Hotkey { Name = "Release" }
            };
        }

        private bool TestCondition(vMixControlNewButtonCommand cmd)
        {
            string expression = cmd.Value;
            AddLog("CONDITION CHECK {0}", expression);
            bool result = false;
            vMixControlButtonHelper.CalculateExpression<bool>(expression, PopulateVariables, ExpressionEvaluateFunction, out result);
            return result;
        }

        private int GetVariableIndex(int number)
        {
            return _variables.ContainsKey(number) ? number : -1;
        }

        private async Task ExecutionThread(object _state, CancellationToken cancellationToken)
        {
            vMixAPI.State state = (vMixAPI.State)_state;
            Stack<bool?> _conditions = new Stack<bool?>();
            int _jumpCount = 0;
            ClearLog();
            BlinkBorderColor = Colors.Lime;
            var inputNumberByKey = state?.Inputs?.GroupBy(x => x.Key)
                .ToDictionary(g => g.Key, g => (int?)g.First().Number)
                ?? new Dictionary<string, int?>();
            // Снимок коллекции команд, чтобы её изменение пользователем во время выполнения
            // не приводило к InvalidOperationException при обращении к ObservableCollection.
            var commands = _commands.ToList();
            for (int _pointer = 0; _pointer < commands.Count; _pointer++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int parameter = 0;
                string strparameter = "";
                bool? conditionResult = null;
                var cmd = commands[_pointer];
                object cachedObjectParameter = null;
                bool cachedObjectParameterSet = false;
                object GetObjectParameter()
                {
                    if (!cachedObjectParameterSet)
                    {
                        cachedObjectParameter = CalculateObjectParameter(cmd);
                        cachedObjectParameterSet = true;
                    }

                    return cachedObjectParameter;
                }

                if (!cmd.IsExecutable) continue;

                var cond = new bool?(true);
                if (_conditions.Count > 0)
                    cond = _conditions.Peek();
                if ((cond.HasValue && cond.Value) ||
                    (cmd.Action.Function == NewNativeFunctions.IF ||
                     cmd.Action.Function == NewNativeFunctions.ENDIF ||
                     cmd.Action.Function == NewNativeFunctions.HASVARIABLE ||
                     cmd.Action.Function == NewNativeFunctions.ISPRESSED ||
                     cmd.Action.Function == NewNativeFunctions.ELSE))
                    if (cmd.Action.Native)
                    {
                        switch (cmd.Action.Function)
                        {
                            case NewNativeFunctions.NEXTPAGE:
                                Messenger.Default.Send(new PageNavigationMessage() { Mode = PageNavigationMode.Next });
                                break;
                            case NewNativeFunctions.PREVPAGE:
                                Messenger.Default.Send(new PageNavigationMessage() { Mode = PageNavigationMode.Previous });
                                break;
                            case NewNativeFunctions.SETPAGE:
                                vMixControlButtonHelper.CalculateExpression<int>(cmd.Value, PopulateVariables, ExpressionEvaluateFunction, out parameter);
                                Messenger.Default.Send(new PageNavigationMessage() { Mode = PageNavigationMode.SetIndex, PageIndex = parameter });
                                break;
                            case NewNativeFunctions.WIN:
                                Process.Start(GetObjectParameter().ToString());
                                break;
                            case NewNativeFunctions.API:

                                strparameter = string.Format("http://{0}", GetObjectParameter().ToString());
                                Uri uri;
                                if (Uri.TryCreate(strparameter, UriKind.Absolute, out uri))
                                {
                                    await vMixAPI.APIRequestManagerV2.GetApiResponseAsync(strparameter);
                                    AddLog("{1}) API {0}", strparameter, _pointer + 1);
                                }
                                else
                                    AddLog("{1}) API WRONG URL = {0}", strparameter, _pointer + 1);
                                break;
                            case NewNativeFunctions.API_POST:
                                strparameter = string.Format("http://{0}", GetObjectParameter().ToString());
                                Uri uripost;
                                if (Uri.TryCreate(strparameter, UriKind.Absolute, out uripost))
                                {
                                    await vMixAPI.APIRequestManagerV2.GetApiResponseAsync(strparameter, post: true);
                                    AddLog("{1}) API POST {0}", strparameter, _pointer + 1);
                                }
                                else
                                    AddLog("{1}) API POST WRONG URL = {0}", strparameter, _pointer + 1);
                                break;
                            case NewNativeFunctions.DELAY:
                                vMixControlButtonHelper.CalculateExpression<int>(cmd.Value, PopulateVariables, ExpressionEvaluateFunction, out parameter);
                                AddLog("{2}) DELAY {0} [{1}]", cmd.Value, parameter, _pointer + 1);
                                var bs = DateTime.Now;
                                await Task.Delay(parameter, cancellationToken);
                                AddLog("{1}) DELAY СOMPLETED IN {0}ms", (DateTime.Now - bs).TotalMilliseconds, _pointer + 1);
                                break;
                            case NewNativeFunctions.UPDATESTATE:
                            case NewNativeFunctions.SYNC:
                                AddLog("{0}) STATE UPDATING", _pointer + 1);
                                RunOnUiThread(() => Messenger.Default.Send(new SyncStateRequestMessage() { Force = true }));
                                break;
                            case NewNativeFunctions.UPDATEINTERNALBUTTONSTATE:
                            case NewNativeFunctions.SYNCINTERNALBUTTONSTATE:
                                AddLog("{0}) INTERNAL BUTTON STATE UPDATING", _pointer + 1);
                                RunOnUiThread(() => _internalState?.UpdateAsync());
                                break;
                            case NewNativeFunctions.GOTO:
                                if (_jumpCount >= 5)
                                {
                                    ClearLog();
                                    _jumpCount = 0;
                                }
                                vMixControlButtonHelper.CalculateExpression<int>(cmd.SelectedIndex, PopulateVariables, ExpressionEvaluateFunction, out parameter);
                                AddLog("{2}) GOTO {0} [{1}]", cmd.SelectedIndex, parameter, _pointer + 1);
                                if (parameter >= 0 && parameter < commands.Count)
                                    _pointer = parameter - 1;
                                _jumpCount++;
                                break;
                            case NewNativeFunctions.EXECLINK:
                                strparameter = GetObjectParameter()?.ToString() ?? string.Empty;
                                AddLog("{2}) EXECLINK {0} [{1}]", cmd.Value, strparameter, _pointer + 1);
                                RunOnUiThread(() => Messenger.Default.Send(new HotkeyLinkMessage() { Link = strparameter, Parameter = ScriptExecutionDispatchRuntime.CreateOutgoingParameter(null) }));
                                break;
                            case NewNativeFunctions.LIVETOGGLE:
                                AddLog("{0}) LIVETOGGLE", _pointer + 1);
                                RunOnUiThread(() => Messenger.Default.Send(new LIVEToggleMessage() { State = 2 }));
                                break;
                            case NewNativeFunctions.LIVEOFF:
                                AddLog("{0}) LIVEOFF", _pointer + 1);
                                RunOnUiThread(() => Messenger.Default.Send(new LIVEToggleMessage() { State = 0 }));
                                break;
                            case NewNativeFunctions.LIVEON:
                                AddLog("{0}) LIVEON", _pointer + 1);
                                RunOnUiThread(() => Messenger.Default.Send(new LIVEToggleMessage() { State = 1 }));
                                break;
                            case NewNativeFunctions.IF:
                                conditionResult = cond.HasValue && cond.Value ? new bool?(TestCondition(cmd)) : null;
                                AddLog("{1}) IF {0}", conditionResult, _pointer + 1);
                                _conditions.Push(conditionResult);
                                break;
                            case NewNativeFunctions.ELSE:
                                AddLog("{0}) ELSE EXECUTED", _pointer + 1);
                                _conditions.Push(!_conditions.Pop());
                                break;
                            case NewNativeFunctions.HASVARIABLE:
                                vMixControlButtonHelper.CalculateExpression<int>(cmd.SelectedIndex, PopulateVariables, ExpressionEvaluateFunction, out parameter);
                                conditionResult = cond.HasValue && cond.Value ? new bool?(GetVariableIndex(parameter) != -1) : null;
                                AddLog("{2}) HASVARIABLE {0} IS {1}", parameter, conditionResult, _pointer + 1);
                                _conditions.Push(conditionResult);
                                break;
                            case NewNativeFunctions.ISPRESSED:
                                AddLog("{1}) BUTTON PUSHED = {0}", IsPushed, _pointer + 1);
                                _conditions.Push(IsPushed);
                                break;
                            case NewNativeFunctions.ENDIF:
                                AddLog("{0}) END IF", _pointer + 1);
                                _conditions.Pop();
                                break;
                            case NewNativeFunctions.SETVARIABLE:

                                vMixControlButtonHelper.CalculateExpression<int>(cmd.SelectedIndex, PopulateVariables, ExpressionEvaluateFunction, out int calc);
                                var idx = GetVariableIndex(calc);
                                var tobj = GetObjectParameter();
                                AddLog("{2}) SETVARIABLE {0} TO {1}", idx, tobj, _pointer + 1);
                                if (idx == -1)
                                {
                                    vMixControlButtonHelper.CalculateExpression<int>(cmd.SelectedIndex, PopulateVariables, ExpressionEvaluateFunction, out var variableValue);
                                    _variables.AddOrUpdate(variableValue, tobj, (k, v) => tobj);
                                }
                                else
                                    _variables.AddOrUpdate(idx, tobj, (k, v) => tobj);
                                break;
                            case NewNativeFunctions.SETGLOBALVARIABLE:
                                var isgidx = vMixControlButtonHelper.CalculateExpression<int>(cmd.SelectedIndex, PopulateVariables, ExpressionEvaluateFunction, out var gidx);
                                var isgstr = vMixControlButtonHelper.CalculateExpression<string>(cmd.SelectedIndex, PopulateVariables, ExpressionEvaluateFunction, out var gname);
                                var gtobj = GetObjectParameter();
                                AddLog("{2}) SETGLOBALVARIABLE {0} TO {1}", isgidx ? gidx.ToString() : gname, gtobj, _pointer + 1);
                                if (!isgidx)
                                    Messenger.Default.Send(new SetGlobalVariable() { Index = gidx, Value = gtobj.ToString() });
                                else
                                    Messenger.Default.Send(new SetGlobalVariable() { Name = gname, Value = gtobj.ToString() });
                                break;
                            case NewNativeFunctions.VALUECHANGED:

                                var obj = GetObjectParameter().ToString();
                                var key = (string.Format(cmd.Value, cmd.InputKey));
                                var hasKey = _trackedValues.ContainsKey(key);
                                AddLog("{2}) VALUECHANGED {0} IS {1}", obj, hasKey, _pointer + 1);
                                _conditions.Push(hasKey ? obj != _trackedValues[key] : false);
                                _trackedValues[key] = obj;
                                break;
                            case NewNativeFunctions.SETBUTTONCOLOR:
                                vMixControlButtonHelper.CalculateExpression<int>(cmd.SelectedIndex, PopulateVariables, ExpressionEvaluateFunction, out parameter);
                                RunOnUiThread(() =>
                                {
                                    if (parameter >= 0 && vMixWidgetSettingsViewModel.Colors.Count > parameter)
                                    {
                                        Color = vMixWidgetSettingsViewModel.Colors[parameter].A;
                                        BorderColor = vMixWidgetSettingsViewModel.Colors[parameter].B;
                                    }
                                });

                                break;
                        }
                    }
                    else if (state != null)
                    {
                        var key = Utils.FindInputKeyByVariable(cmd.InputKey ?? "NOKEY", Dispatcher);


                        inputNumberByKey.TryGetValue(key, out var input);


                        object calculatedParameter = null;
                        switch (cmd.Action.NumericValue)
                        {
                            case NumericValueType.Integer:
                                vMixControlButtonHelper.CalculateExpression(cmd.Value, PopulateVariables, ExpressionEvaluateFunction, out int p1);
                                calculatedParameter = p1;
                                break;
                            case NumericValueType.Float:
                                vMixControlButtonHelper.CalculateExpression(cmd.Value, PopulateVariables, ExpressionEvaluateFunction, out float p1f);
                                calculatedParameter = p1f;
                                break;
                            default:
                                vMixControlButtonHelper.CalculateExpression(cmd.Value, PopulateVariables, ExpressionEvaluateFunction, out string p1s);
                                calculatedParameter = p1s;
                                break;
                        }

                        vMixControlButtonHelper.CalculateExpression(cmd.SelectedIndex, PopulateVariables, ExpressionEvaluateFunction, out string index);
                        vMixControlButtonHelper.CalculateExpression(cmd.SelectedName, PopulateVariables, ExpressionEvaluateFunction, out string selectedName);
                        if (string.IsNullOrEmpty(selectedName))
                            selectedName = cmd.SelectedName;

                        var formatter = new XPathNewFormattingArgs(key, input.HasValue ? input.Value : -2,
                            cmd.Action.NumericValue == NumericValueType.Integer ? ((int)calculatedParameter).ToString(CultureInfo.InvariantCulture) :
                            (cmd.Action.NumericValue == NumericValueType.Float ? ((float)calculatedParameter).ToString(CultureInfo.InvariantCulture) : (string)calculatedParameter),
                            index, selectedName,
                            cmd.Mix, cmd.Channel, cmd.Duration);

                        var command = (cmd.Action.FormatString ?? string.Empty).ReplacePlaceholdersFromObject(formatter);

                        if (string.IsNullOrWhiteSpace(cmd.Action.DirectPath) || !string.IsNullOrWhiteSpace(cmd.SelectedName))
                            AddLog("{2}) SEND {0} WITH RESULT {1}", command, state.SendFunction(command, false, timeout: cmd.Action.Timeout), _pointer + 1);
                        else
                        {
                            vMixControlButtonHelper.CalculateExpression(cmd.Value, PopulateVariables, ExpressionEvaluateFunction, out int p1);


                            var path = (cmd.Action.DirectPath ?? string.Empty).ReplacePlaceholdersFromObject(formatter);//string.Format(cmd.Action.DirectPath, key, p1, Dispatcher.Invoke(() => CalculateObjectParameter(cmd)), p1 - 1, input ?? 0, string.IsNullOrWhiteSpace(key) ? "" : "Input=");
                            object value;
                            switch (cmd.Action.DirectValueType)
                            {
                                case "Input":
                                    value = (object)key;
                                    break;
                                case "String":
                                    value = GetObjectParameter()?.ToString() ?? "";
                                    break;
                                default:
                                    vMixControlButtonHelper.CalculateExpression<int>(cmd.Value, PopulateVariables, ExpressionEvaluateFunction, out p1);
                                    value = p1;
                                    break;
                            }
                            AddLog("{2}) SET {0} TO {1}", path, value, _pointer + 1);

                            //translate (+/-=number) into expression
                            if (value is string strvalue && _isExpression.IsMatch(strvalue))
                            {
                                var expr = _isExpression.Split(strvalue);
                                object p2 = null;
                                vMixControlButtonHelper.CalculateExpression<object>(string.Format("1 * _('{0}') {1} {2}", path, expr[1], expr[2]), PopulateVariables, ExpressionEvaluateFunction, out p2);
                                value = p2?.ToString() ?? "";
                            }

                            SetValueByPath(state, path, value);
                            int flag = 0;
                            // Compare by value, not by reference: state properties may be boxed
                            // value types, where reference comparison never matches.
                            while (!Equals(GetValueByPath(state, path), value))
                            {
                                await Task.Delay(50, cancellationToken);
                                if (++flag > 10)
                                    break;
                            }
                        }
                        //_waitBeforeUpdate = Math.Max((_internalState ?? state).Transitions[cmd.Action.TransitionNumber].Duration, _waitBeforeUpdate);
                    }
                    else
                        AddLog("{0}) {1} IS NOT EXECUTED", _pointer + 1, cmd.Action.Function);
            }
            _conditions.Clear();
        }

        private object CalculateObjectParameter(vMixControlNewButtonCommand cmd)
        {
            object result = null;
            vMixControlButtonHelper.CalculateExpression<object>(string.Format(cmd.Value, Utils.FindInputKeyByVariable(cmd.InputKey, Dispatcher))?.ToString() ?? "", PopulateVariables, ExpressionEvaluateFunction, out result);
            return result ?? cmd.Value;
        }

        public override void ExecuteHotkey(int index)
        {
            base.ExecuteHotkey(index);
            switch (index)
            {
                case 0:
                    ExecuteScriptCommand.Execute(null);
                    break;
                case 1:
                    StopScriptCommand.Execute(null);
                    break;
                case 2:
                    Variables.Clear();
                    break;
                case 3:
                    IsPushed = true;
                    ExecuteScriptCommand.Execute(null);
                    break;
                case 4:
                    IsPushed = false;
                    ExecuteScriptCommand.Execute(null);
                    break;
            }
        }

        public override void ExecuteHotkey(int index, object parameter)
        {
            if (parameter is ScriptExecutionDispatchPayload dispatchPayload)
            {
                _executionChainToken = dispatchPayload.ChainToken;
                parameterValue = dispatchPayload.Payload;
            }
            else
            {
                _executionChainToken = ScriptExecutionDispatchRuntime.CurrentChain;
                parameterValue = parameter;
            }

            base.ExecuteHotkey(index, parameter);
            ExecuteHotkey(index);
        }

        public override void BeforePropertiesChanged()
        {
            _isPropertiesEditing = true;
            base.BeforePropertiesChanged();
        }

        public override void AfterPropertiesChanged()
        {
            base.AfterPropertiesChanged();

            BlinkBorderColor = BorderColor;
            CheckScriptLoop();

            _isPropertiesEditing = false;
        }

        private void CheckScriptLoop()
        {
            ScriptLoopAnalyzer.RefreshPotentialLoopWarnings();
        }

        public override void Update()
        {
            base.Update();
            if (AutoStart)
                ExecuteScriptCommand.Execute(null);
            //CheckScriptLoop();
        }

        protected override void Dispose(bool managed)
        {
            if (_disposed) return;
            Messenger.Default.Unregister(this);
            XmlDocumentMessenger.OnDocumentDownloaded -= OnXmlDocumentDownloaded;
            if (managed)
            {
                // Request cancellation and dispose CancellationTokenSource
                _executionCts?.Cancel();
                _executionCts?.Dispose();
                _executionCts = null;

                // Dispose the task if it's still running (though cancellation should handle it)
                if (_currentExecutionTask != null && !_currentExecutionTask.IsCompleted)
                {
                    _ = _currentExecutionTask.ContinueWith(t =>
                    {
                        var ignored = t.Exception;
                    }, TaskContinuationOptions.OnlyOnFaulted);
                }
                _currentExecutionTask = null;

                base.Dispose(managed);
                GC.SuppressFinalize(this);
            }
        }
    }
}
