using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using WinRT;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Graphics;
using Windows.Storage;
using Uconnect.Models;
using Uconnect.Services;
using Uconnect.Helpers;

namespace Uconnect
{
    public sealed partial class MainWindow : Window
    {
        private BluetoothService _btService;

        private DispatcherTimer _statusTimer;
        private DispatcherTimer _volumeDebounceTimer;
        private byte _pendingVolume = 7;
        private byte _cachedTripleTap = 0xA2;
        private bool _isBusy = false;
        private bool _isProgrammaticUpdate = false;
        private DateTime _lastGameModeClick = DateTime.MinValue;

       
        private DeviceInformation _currentDevice;
        private string _connectedMacAddress;
        private DeviceWatcher _deviceWatcher;
        public ObservableCollection<BtDeviceInfo> FoundDevices { get; } = new ObservableCollection<BtDeviceInfo>();
        private ApplicationDataContainer _localSettings = ApplicationData.Current.LocalSettings;
        private AppWindow _appWindow;
        private List<ButtonActionItem> _availableActions;

        public MainWindow()
        {
            this.InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            IntPtr hWnd = this.As<IWindowNative>().WindowHandle;
            WindowId wndId = Win32Interop.GetWindowIdFromWindow(hWnd);
            _appWindow = AppWindow.GetFromWindowId(wndId);
            _appWindow.Resize(new SizeInt32(1000, 950));

            _btService = new BluetoothService();
            _btService.LogReceived += LogToUi;
            _btService.PacketReceived += HandlePacket;
            _btService.ConnectionLost += () => DispatcherQueue.TryEnqueue(Disconnect);

            DeviceList.ItemsSource = FoundDevices;
            InitButtonCombos();
            InitTimers();

            NavView.SelectedItem = NavConnect;
            LoadSavedSettings();
            LogToUi("Приложение готово.");
        }

        private void InitButtonCombos()
        {
            _availableActions = BtConstants.GetActionItems();
            ComboTap.ItemsSource = _availableActions;
            ComboDouble.ItemsSource = _availableActions;
            ComboLong.ItemsSource = _availableActions;

            ComboTap.DisplayMemberPath = "Name";
            ComboDouble.DisplayMemberPath = "Name";
            ComboLong.DisplayMemberPath = "Name";

            ComboTap.SelectedIndex = 0;
            ComboDouble.SelectedIndex = 0;
            ComboLong.SelectedIndex = 0;
        }

        private void InitTimers()
        {
            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _statusTimer.Tick += async (s, e) => {
                if (_btService.IsConnected)
                {
                    await ScanForWindowsBattery();
                    
                    await _btService.SendCommandAsync(BtConstants.CMD_GET_STATE);
                }
            };

            _volumeDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _volumeDebounceTimer.Tick += VolumeDebounceTimer_Tick;
        }

       

        private void ConnectBtn_Click(object sender, RoutedEventArgs e)
        {
            string mac = MacAddressInput.Text.Trim();
            if (!string.IsNullOrEmpty(mac)) ConnectToDevice(mac);
        }

        private async void ConnectToDevice(string inputMac)
        {
            if (_btService.IsConnected || _isBusy) return;
            _isBusy = true;

            ConnectBtn.IsEnabled = false;
            ConnectStatusText.Text = "Подключение...";
            ScanProgress.IsActive = true;
            ScanProgress.Visibility = Visibility.Visible;

            try
            {
              
                DeviceInformation targetDevice = null;
                if (DeviceList.SelectedItem is BtDeviceInfo selected && selected.MacAddress == inputMac)
                    targetDevice = await DeviceInformation.CreateFromIdAsync(selected.Id);

                if (targetDevice == null)
                {
                    var devices = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelector());
                    string cleanMac = inputMac.Replace(":", "").ToLower();
                    targetDevice = devices.FirstOrDefault(d => d.Id.ToLower().Replace(":", "").Contains(cleanMac));
                }

                if (targetDevice == null) throw new Exception("Устройство не найдено. Сопрягите его в Windows.");

                _currentDevice = targetDevice;
                _connectedMacAddress = inputMac;

              
                await _btService.ConnectAsync(targetDevice.Id);

                SaveSetting("SavedMac", inputMac);

                DispatcherQueue.TryEnqueue(() => {
                    ConnectStatusText.Text = "Подключено!";

                    DeviceNameTitle.Text = _currentDevice.Name;

                    NavHeadphones.IsEnabled = true;
                    NavView.SelectedItem = NavHeadphones;
                    LoadSavedSettings();
                });

                _statusTimer.Start();
                _ = ScanForWindowsBattery();

              
                await Task.Delay(500);
                byte[] initButtons = { 0x07, 0x08, 0xA2, 0x07 };
                await SendButtonCommand(initButtons);

                await Task.Delay(500);
                await _btService.SendCommandAsync(BtConstants.CMD_GET_STATE);
            }
            catch (Exception ex)
            {
                DispatcherQueue.TryEnqueue(() => {
                    ConnectStatusText.Text = $"Err: {ex.Message}";
                    ConnectBtn.IsEnabled = true;
                });
                Disconnect();
            }
            finally
            {
                _isBusy = false;
                DispatcherQueue.TryEnqueue(() => {
                    ScanProgress.IsActive = false;
                    ScanProgress.Visibility = Visibility.Collapsed;
                });
            }
        }

        private void Disconnect()
        {
            _statusTimer.Stop();
            _btService.Dispose();
            ConnectBtn.IsEnabled = true;
            NavHeadphones.IsEnabled = false;
            if (NavView.SelectedItem == NavHeadphones) NavView.SelectedItem = NavConnect;

         
            BatteryText.Text = "--%";
            DeviceNameTitle.Text = "Device";

            LogToUi("Отключено.");
        }

       

        private void HandlePacket(byte[] packet)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                _isProgrammaticUpdate = true;
                try
                {
                  
                    if (packet.Length == 9 && packet[3] == 0x11)
                    {
                        byte vol = packet[6];
                        UpdateVoiceUiFromState(vol, 0xFF);
                        SaveSetting("SavedVolume", (int)vol);
                        return;
                    }

                    int payloadStart = 4;
                    byte len = packet[3];
                    if (payloadStart + len > packet.Length - 2) return;

                    byte[] data = packet.Skip(payloadStart).Take(len).ToArray();
                    byte cmd = data[0];

                    switch (cmd)
                    {
                        case 0x01: // STATE
                            if (data.Length > 1)
                            {
                                if (data[1] == 0x08 && data.Length >= 6)
                                { // Buttons
                                    _cachedTripleTap = data[4];
                                    UpdateButtonUiFromState(data[2], data[3], data[5]);
                                }
                                else if (data[1] == 0x16 && data.Length >= 3)
                                { // Battery via Packet
                                    UpdateBatteryUI(data[2]);
                                }
                            }
                            break;

                        case 0x04: // Game Mode Status
                            if ((DateTime.Now - _lastGameModeClick).TotalSeconds > 1.5)
                            {
                                if (data.Length >= 2) GameModeToggle.IsOn = (data[1] == 0x01);
                            }
                            break;

                        case 0x09: // ANC Status
                            if (data.Length >= 2) UpdateNoiseButtons(data[1]);
                            break;
                    }
                }
                finally { _isProgrammaticUpdate = false; }
            });
        }

       

        private void UpdateNoiseButtons(byte mode)
        {
            SaveSetting("NoiseMode", (int)mode);
            var accentBrush = (SolidColorBrush)Application.Current.Resources["SystemControlHighlightAccentBrush"];
            var textOnAccent = new SolidColorBrush(Colors.White);

            void SetActive(Button b, bool isActive)
            {
                if (isActive) { b.Background = accentBrush; b.Foreground = textOnAccent; }
                else { b.ClearValue(Control.BackgroundProperty); b.ClearValue(Control.ForegroundProperty); }
            }

            bool isAnc = (mode == 0xB1 || mode == 0xD1 || mode == 0xC1 || mode == 0xA1);

            SetActive(UiBtnAnc, isAnc);
            SetActive(UiBtnOff, mode == 0xB0);
            SetActive(UiBtnTrans, mode == 0xB2);

            AncLevelPanel.Visibility = isAnc ? Visibility.Visible : Visibility.Collapsed;

            if (isAnc)
            {
                SetActive(BtnAncAdapt, mode == 0xD1);
                SetActive(BtnAncLight, mode == 0xC1);
                SetActive(BtnAncMedium, mode == 0xB1);
                SetActive(BtnAncDeep, mode == 0xA1);
            }
        }

        private void HighlightEqButton(string btnName)
        {
            SaveSetting("EqPreset", btnName);
            Button[] btns = { BtnEqClassic, BtnEqJazz, BtnEqElectro, BtnEqPop, BtnEqRock, BtnEqClassic2, BtnEqBass, BtnEqTreble };
            var accentBrush = (SolidColorBrush)Application.Current.Resources["SystemControlHighlightAccentBrush"];
            var textOnAccent = new SolidColorBrush(Colors.White);

            foreach (var b in btns)
            {
                if (b.Name == btnName) { b.Background = accentBrush; b.Foreground = textOnAccent; }
                else { b.ClearValue(Control.BackgroundProperty); b.ClearValue(Control.ForegroundProperty); }
            }
        }

        private void HighlightLangButton(byte langCode)
        {
            var accentBrush = (SolidColorBrush)Application.Current.Resources["SystemControlHighlightAccentBrush"];
            var textOnAccent = new SolidColorBrush(Colors.White);
            void SetState(Button btn, bool active)
            {
                if (active) { btn.Background = accentBrush; btn.Foreground = textOnAccent; }
                else { btn.ClearValue(Control.BackgroundProperty); btn.ClearValue(Control.ForegroundProperty); }
            }
            SetState(BtnLangEng, langCode == 0);
            SetState(BtnLangChi, langCode == 1);
            SetState(BtnLangRing, langCode == 2);
        }

     

        private void BtnAnc_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_ANC_ON); UpdateNoiseButtons(0xB1); }
        private void BtnOff_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_ANC_OFF); UpdateNoiseButtons(0xB0); }
        private void BtnTrans_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_TRANSPARENCY); UpdateNoiseButtons(0xB2); }

        private void BtnAncAdapt_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_ANC_ADAPTIVE); UpdateNoiseButtons(0xD1); }
        private void BtnAncLight_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_ANC_LIGHT); UpdateNoiseButtons(0xC1); }
        private void BtnAncMedium_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_ANC_MEDIUM); UpdateNoiseButtons(0xB1); }
        private void BtnAncDeep_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_ANC_DEEP); UpdateNoiseButtons(0xA1); }

        private void HandleEqClick(object sender, byte[] cmd) { _btService.SendCommandAsync(cmd); if (sender is Button btn) HighlightEqButton(btn.Name); }
        private void Eq_Classic_Click(object sender, RoutedEventArgs e) => HandleEqClick(sender, BtConstants.CMD_EQ_CLASSIC);
        private void Eq_Jazz_Click(object sender, RoutedEventArgs e) => HandleEqClick(sender, BtConstants.CMD_EQ_JAZZ);
        private void Eq_Electro_Click(object sender, RoutedEventArgs e) => HandleEqClick(sender, BtConstants.CMD_EQ_ELECTRO);
        private void Eq_Pop_Click(object sender, RoutedEventArgs e) => HandleEqClick(sender, BtConstants.CMD_EQ_POP);
        private void Eq_Rock_Click(object sender, RoutedEventArgs e) => HandleEqClick(sender, BtConstants.CMD_EQ_ROCK);
        private void Eq_Classic2_Click(object sender, RoutedEventArgs e) => HandleEqClick(sender, BtConstants.CMD_EQ_CLASSICAL);
        private void Eq_Bass_Click(object sender, RoutedEventArgs e) => HandleEqClick(sender, BtConstants.CMD_EQ_BASS);
        private void Eq_Treble_Click(object sender, RoutedEventArgs e) => HandleEqClick(sender, BtConstants.CMD_EQ_TREBLE);

        private async void GameModeToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isProgrammaticUpdate) return;
            _lastGameModeClick = DateTime.Now;
            SaveSetting("GameMode", GameModeToggle.IsOn);
            if (!_btService.IsConnected) return;

            if (GameModeToggle.IsOn)
            {
                await _btService.SendCommandAsync(BtConstants.CMD_GAME_ON_1_RAW);
                await Task.Delay(50);
                await _btService.SendCommandAsync(BtConstants.CMD_GAME_ON_2_RAW);
            }
            else
            {
                await _btService.SendCommandAsync(BtConstants.CMD_GAME_OFF_RAW);
                await Task.Delay(50);
                await _btService.SendCommandAsync(BtConstants.CMD_GAME_OFF_2_RAW);
            }
        }

        private void SpatialAudioToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isProgrammaticUpdate) return;
            SaveSetting("SpatialAudio", SpatialAudioToggle.IsOn);
            _btService.SendCommandAsync(SpatialAudioToggle.IsOn ? BtConstants.CMD_SPATIAL_ON : BtConstants.CMD_SPATIAL_OFF);
        }

        private void LdacToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isProgrammaticUpdate) return;
            SaveSetting("Ldac", LdacToggle.IsOn);
            _btService.SendCommandAsync(LdacToggle.IsOn ? BtConstants.CMD_LDAC_ON : BtConstants.CMD_LDAC_OFF);
        }

        private void DualConnectionToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isProgrammaticUpdate) return;
            SaveSetting("DualConnection", DualConnectionToggle.IsOn);
            _btService.SendCommandAsync(DualConnectionToggle.IsOn ? BtConstants.CMD_DUAL_ON : BtConstants.CMD_DUAL_OFF);
        }

       

        private async Task SendButtonCommand(byte[] btns)
        {
            if (!_btService.IsConnected) return;
            byte cmdId = 0x0A;
            byte prefix = 0x08;
            byte[] suffix = { 0x86, 0x00, 0x00, 0x01 };

            byte[] payload = new byte[1 + 1 + 4 + 4];
            payload[0] = cmdId;
            payload[1] = prefix;
            Array.Copy(btns, 0, payload, 2, 4);
            Array.Copy(suffix, 0, payload, 6, 4);

            await _btService.SendCommandAsync(payload);
            await Task.Delay(200);
            await _btService.SendCommandAsync(BtConstants.CMD_GET_STATE);
        }

        private void ButtonConfig_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isProgrammaticUpdate || !_btService.IsConnected) return;
            byte tap = (byte)((ComboTap.SelectedItem as ButtonActionItem)?.Code ?? 0);
            byte dbl = (byte)((ComboDouble.SelectedItem as ButtonActionItem)?.Code ?? 0);
            byte lng = (byte)((ComboLong.SelectedItem as ButtonActionItem)?.Code ?? 0);
            _ = SendButtonCommand(new byte[] { tap, dbl, _cachedTripleTap, lng });
        }

        private void UpdateButtonUiFromState(byte tap, byte dbl, byte lng)
        {
            void Set(ComboBox cb, byte val)
            {
                var item = _availableActions.FirstOrDefault(x => x.Code == val);
                if (item != null) cb.SelectedItem = item;
                else if (val == 0) cb.SelectedItem = _availableActions.FirstOrDefault(x => x.Code == 0);
            }
            Set(ComboTap, tap);
            Set(ComboDouble, dbl);
            Set(ComboLong, lng);
        }

        private async void BtnSendCustom_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrEmpty(CustomCmdInput.Text)) return;
                string raw = CustomCmdInput.Text.Replace(" ", "").Trim();
                byte[] bytes = new byte[raw.Length / 2];
                for (int i = 0; i < bytes.Length; i++) bytes[i] = Convert.ToByte(raw.Substring(i * 2, 2), 16);
                await _btService.SendRawAsync(bytes);
            }
            catch (Exception ex) { LogToUi($"Hex Error: {ex.Message}"); }
        }

        private async void VolumeDebounceTimer_Tick(object sender, object e)
        {
            _volumeDebounceTimer.Stop();
            if (!_btService.IsConnected) return;
            SaveSetting("SavedVolume", (int)_pendingVolume);
            await _btService.SendCommandAsync(new byte[] { 0x11, 0x01, _pendingVolume });
        }

        private void SliderPromptVol_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
          
            if (_isProgrammaticUpdate || _volumeDebounceTimer == null) return;
            _pendingVolume = (byte)e.NewValue;
            TxtPromptVol.Text = $"Level {_pendingVolume}";
            _volumeDebounceTimer.Stop(); _volumeDebounceTimer.Start();
        }

        private void UpdateVoiceUiFromState(byte vol, byte lang)
        {
            if (vol < 1) vol = 1; if (vol > 15) vol = 15;
            if ((int)SliderPromptVol.Value != vol) SliderPromptVol.Value = vol;
            TxtPromptVol.Text = $"Level {vol}";
            if (lang != 0xFF) HighlightLangButton(lang);
        }

        private void BtnLangEnglish_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_LANG_ENGLISH); HighlightLangButton(0); SaveSetting("SavedLanguage", 0); }
        private void BtnLangChinese_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_LANG_CHINESE); HighlightLangButton(1); SaveSetting("SavedLanguage", 1); }
        private void BtnLangRing_Click(object sender, RoutedEventArgs e) { _btService.SendCommandAsync(BtConstants.CMD_LANG_RING); HighlightLangButton(2); SaveSetting("SavedLanguage", 2); }

        // --- СИСТЕМНЫЕ МЕТОДЫ (БАТАРЕЯ) ---

        private async Task ScanForWindowsBattery()
        {
            try
            {
                // Ищем все устройства, у которых есть свойство BatteryLevel
                string aqs = "System.Devices.Aep.IsConnected:=System.StructuredQueryType.Boolean#True";
                var devices = await DeviceInformation.FindAllAsync(aqs, new[] { BtConstants.BATTERY_PROP_KEY }, DeviceInformationKind.AssociationEndpoint);

                foreach (var dev in devices)
                {
                    bool match = false;

                    // 1. Проверяем по MAC (если есть)
                    if (!string.IsNullOrEmpty(_connectedMacAddress))
                    {
                        string cleanMac = _connectedMacAddress.Replace(":", "").ToUpper();
                        if (dev.Id.ToUpper().Replace(":", "").Contains(cleanMac)) match = true;
                    }

                    // 2. ИСПРАВЛЕНИЕ 3: Если подключено устройство, проверяем по его имени
                    if (!match && _currentDevice != null)
                    {
                        if (dev.Name.Contains(_currentDevice.Name, StringComparison.OrdinalIgnoreCase)) match = true;
                    }

                    // 3. Fallback (для старых версий или других имен)
                    if (!match && (dev.Name.Contains("Max5c") || dev.Name.Contains("UGREEN"))) match = true;

                    // Если нашли наше устройство — пробуем достать заряд
                    if (match && dev.Properties.TryGetValue(BtConstants.BATTERY_PROP_KEY, out object bObj) && bObj != null)
                    {
                        int lvl = -1;
                        if (bObj is byte b) lvl = b; else if (bObj is int i) lvl = i; else if (bObj is IConvertible c) lvl = c.ToInt32(null);

                        if (lvl >= 0)
                        {
                            UpdateBatteryUI(lvl);
                            return; // Нашли — выходим
                        }
                    }
                }
            }
            catch (Exception ex) { LogToUi($"Bat Scan: {ex.Message}"); }
        }

        private void UpdateBatteryUI(int percent)
        {
            DispatcherQueue.TryEnqueue(() => {
                BatteryText.Text = $"{percent}%";
                if (percent > 90) BatteryIcon.Glyph = "\uEBAA";
                else if (percent > 60) BatteryIcon.Glyph = "\uEBA8";
                else if (percent > 30) BatteryIcon.Glyph = "\uEBA6";
                else BatteryIcon.Glyph = "\uEBA2";
            });
        }

        private void ScanBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_deviceWatcher != null)
            {
                _deviceWatcher.Stop(); _deviceWatcher = null;
                ScanBtn.Content = "Найти устройство";
                ScanProgress.IsActive = false;
                ScanProgress.Visibility = Visibility.Collapsed;
            }
            else
            {
                FoundDevices.Clear();
                ScanBtn.Content = "Остановить";
                ScanProgress.IsActive = true;
                ScanProgress.Visibility = Visibility.Visible;
                _deviceWatcher = DeviceInformation.CreateWatcher(BluetoothDevice.GetDeviceSelector(), new[] { "System.Devices.Aep.IsConnected" }, DeviceInformationKind.AssociationEndpoint);
                _deviceWatcher.Added += (s, i) => DispatcherQueue.TryEnqueue(() => { if (!string.IsNullOrEmpty(i.Name) && !FoundDevices.Any(d => d.Id == i.Id)) FoundDevices.Add(new BtDeviceInfo { Name = i.Name, Id = i.Id, MacAddress = i.Id.Split('-').Last().ToUpper() }); });
                _deviceWatcher.Start();
            }
        }

        private void DeviceList_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (DeviceList.SelectedItem is BtDeviceInfo item) { MacAddressInput.Text = item.MacAddress; ScanBtn_Click(null, null); } }
        private void DisconnectBtn_Click(object sender, RoutedEventArgs e) => Disconnect();
        private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.SelectedItem is NavigationViewItem item)
            {
                string tag = item.Tag.ToString();
                ConnectGrid.Visibility = tag == "Connect" ? Visibility.Visible : Visibility.Collapsed;
                ControlGrid.Visibility = tag == "Headphones" ? Visibility.Visible : Visibility.Collapsed;
                AppSettingsGrid.Visibility = tag == "AppSettings" ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void LogToUi(string text) => DispatcherQueue.TryEnqueue(() => DebugLog.Text += $"[{DateTime.Now:HH:mm:ss}] {text}\n");
        private void SaveSetting(string k, object v) => _localSettings.Values[k] = v;
        private void LoadSavedSettings()
        {
            if (_localSettings.Values.TryGetValue("SavedMac", out object m)) MacAddressInput.Text = m as string;
            if (_localSettings.Values.TryGetValue("GameMode", out object gm)) GameModeToggle.IsOn = (bool)gm;
            if (_localSettings.Values.TryGetValue("SpatialAudio", out object sa)) SpatialAudioToggle.IsOn = (bool)sa;
            if (_localSettings.Values.TryGetValue("Ldac", out object ld)) LdacToggle.IsOn = (bool)ld;
            if (_localSettings.Values.TryGetValue("DualConnection", out object dc)) DualConnectionToggle.IsOn = (bool)dc;
            if (_localSettings.Values.TryGetValue("NoiseMode", out object nm)) UpdateNoiseButtons((byte)(int)nm);
            if (_localSettings.Values.TryGetValue("EqPreset", out object eq)) HighlightEqButton(eq as string);
            if (_localSettings.Values.TryGetValue("SavedVolume", out object vol)) { SliderPromptVol.Value = (int)vol; TxtPromptVol.Text = $"Level {(int)vol}"; }
            if (_localSettings.Values.TryGetValue("SavedLanguage", out object lang)) HighlightLangButton((byte)(int)lang);
        }
    }
}