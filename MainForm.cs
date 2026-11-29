using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NgHuyAPI
{
    internal sealed class MainForm : Form
    {
        private static readonly Color Canvas = Color.FromArgb(245, 246, 246);
        private static readonly Color Surface = Color.White;
        private static readonly Color Ink = Color.FromArgb(32, 35, 37);
        private static readonly Color Muted = Color.FromArgb(101, 108, 112);
        private static readonly Color Line = Color.FromArgb(220, 223, 224);
        private static readonly Color Accent = Color.FromArgb(183, 35, 43);
        private static readonly Color AccentDark = Color.FromArgb(145, 24, 31);
        private static readonly Color Success = Color.FromArgb(33, 128, 83);
        private static readonly Color Warning = Color.FromArgb(181, 116, 20);
        private static readonly Color Neutral = Color.FromArgb(137, 143, 146);

        // Claude Code / Claude Desktop setup is paused for customers (19/10/2026). Flip to true to
        // show the Claude controls again; all the Claude code paths are kept intact.
        private const bool ClaudeEnabled = true; // v1.2.2: Claude Code + Claude Desktop via api.nghuy.tech

        private TextBox _keyBox;
        private CheckBox _showKey;
        private CheckBox _installMissing;
        private ComboBox _claudeModel;
        private ComboBox _codexModel;
        private Button _testButton;
        private Button _setupButton;
        private Button _installButton;
        private Button _installMissingClientsButton;
        private Button _restoreButton;
        private Button _resetButton;
        private Button _refreshButton;
        private Button _clearLogButton;
        private TableLayoutPanel _clientActionsBar;
        private Label _keyState;
        private Label _selectedTargetsLabel;
        private Label _overallState;
        private ProgressBar _progress;
        private RichTextBox _log;
        private StatusDisplay _claudeCodeStatus;
        private StatusDisplay _codexStatus;
        private StatusDisplay _claudeDesktopStatus;
        private StatusDisplay _chatGptStatus;
        private ClientStatus _lastDetection;
        private List<string> _lastModels;
        private Timer _modelLoadTimer;
        private int _modelLoadVersion;
        private string _loadedModelsKey;
        private bool _updatingTargets;
        private bool _targetsManuallyChanged;
        private bool _busy;
        private readonly string _initialInput;

        internal MainForm()
            : this(null)
        {
        }

        internal MainForm(string initialInput)
        {
            _initialInput = string.IsNullOrWhiteSpace(initialInput) ? null : initialInput.Trim();
            Text = "NgHuy API";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(900, 680);
            ClientSize = new Size(980, 720);
            BackColor = Canvas;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            _modelLoadTimer = new Timer();
            _modelLoadTimer.Interval = 400;
            _modelLoadTimer.Tick += async delegate
            {
                _modelLoadTimer.Stop();
                await AutoTestKeyAsync(false);
            };

            BuildInterface();
            WireEvents();
            UpdateTargetControls();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _modelLoadTimer != null)
            {
                _modelLoadTimer.Stop();
                _modelLoadTimer.Dispose();
                _modelLoadTimer = null;
            }
            base.Dispose(disposing);
        }

        private void BuildInterface()
        {
            SuspendLayout();

            Panel header = BuildHeader();
            header.Dock = DockStyle.Fill;

            TableLayoutPanel workspace = new TableLayoutPanel();
            workspace.Dock = DockStyle.Fill;
            workspace.BackColor = Canvas;
            workspace.Padding = new Padding(20, 18, 20, 20);
            workspace.ColumnCount = 2;
            workspace.RowCount = 2;
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300F));
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 64F));
            workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 36F));

            Panel statusPanel = BuildStatusPanel();
            statusPanel.Margin = new Padding(0, 0, 12, 12);
            workspace.Controls.Add(statusPanel, 0, 0);

            Panel setupPanel = BuildSetupPanel();
            setupPanel.Margin = new Padding(0, 0, 0, 12);
            workspace.Controls.Add(setupPanel, 1, 0);

            Panel logPanel = BuildLogPanel();
            logPanel.Margin = new Padding(0);
            workspace.Controls.Add(logPanel, 0, 1);
            workspace.SetColumnSpan(logPanel, 2);

            TableLayoutPanel shell = new TableLayoutPanel();
            shell.Dock = DockStyle.Fill;
            shell.BackColor = Canvas;
            shell.ColumnCount = 1;
            shell.RowCount = 2;
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 92F));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            shell.Controls.Add(header, 0, 0);
            shell.Controls.Add(workspace, 0, 1);
            Controls.Add(shell);

            ResumeLayout(true);
        }

        private Panel BuildHeader()
        {
            Panel header = new Panel();
            header.BackColor = Ink;

            Panel accent = new Panel();
            accent.Dock = DockStyle.Left;
            accent.Width = 6;
            accent.BackColor = Accent;
            header.Controls.Add(accent);

            PictureBox logo = new PictureBox();
            logo.Location = new Point(26, 16);
            logo.Size = new Size(60, 60);
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.BackColor = Color.Transparent;
            logo.Image = LoadLogo();
            header.Controls.Add(logo);

            Label title = new Label();
            title.AutoSize = true;
            title.Location = new Point(103, 17);
            title.Font = new Font("Segoe UI Semibold", 19F, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = Color.White;
            title.Text = "NgHuy API";
            header.Controls.Add(title);

            Label endpoint = new Label();
            endpoint.AutoSize = true;
            endpoint.Location = new Point(105, 56);
            endpoint.Font = new Font("Segoe UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            endpoint.ForeColor = Color.FromArgb(194, 199, 201);
            endpoint.Text = AppPaths.BaseUrl;
            header.Controls.Add(endpoint);

            _overallState = new Label();
            _overallState.Dock = DockStyle.Right;
            _overallState.AutoEllipsis = true;
            _overallState.Width = 300;
            _overallState.Padding = new Padding(0, 0, 24, 0);
            _overallState.TextAlign = ContentAlignment.MiddleRight;
            _overallState.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold, GraphicsUnit.Point);
            _overallState.ForeColor = Color.FromArgb(210, 214, 216);
            _overallState.Text = "Loading status...";
            header.Controls.Add(_overallState);

            return header;
        }

        private Panel BuildStatusPanel()
        {
            Panel panel = SurfacePanel();

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(16, 12, 16, 14);
            layout.ColumnCount = 1;

            _claudeCodeStatus = new StatusDisplay("Claude Code");
            _codexStatus = new StatusDisplay("Codex CLI");
            _claudeDesktopStatus = new StatusDisplay("Claude Desktop");
            _chatGptStatus = new StatusDisplay("ChatGPT app (Codex mode)");
            List<StatusDisplay> rows = ClaudeEnabled
                ? new List<StatusDisplay> { _claudeCodeStatus, _codexStatus, _claudeDesktopStatus, _chatGptStatus }
                : new List<StatusDisplay> { _codexStatus, _chatGptStatus };

            layout.RowCount = rows.Count + 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));

            TableLayoutPanel headingRow = new TableLayoutPanel();
            headingRow.Dock = DockStyle.Fill;
            headingRow.ColumnCount = 2;
            headingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            headingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            headingRow.Margin = new Padding(0);
            headingRow.Controls.Add(SectionHeading("Clients"), 0, 0);

            Label selectHint = new Label();
            selectHint.Dock = DockStyle.Fill;
            selectHint.TextAlign = ContentAlignment.MiddleRight;
            selectHint.Font = new Font("Segoe UI", 8F, FontStyle.Regular, GraphicsUnit.Point);
            selectHint.ForeColor = Muted;
            selectHint.Text = "Tick to select";
            headingRow.Controls.Add(selectHint, 1, 0);
            layout.Controls.Add(headingRow, 0, 0);

            int row = 1;
            foreach (StatusDisplay display in rows)
            {
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
                layout.Controls.Add(display, 0, row++);
            }
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            row++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));

            _clientActionsBar = new TableLayoutPanel();
            _clientActionsBar.Dock = DockStyle.Fill;
            _clientActionsBar.ColumnCount = 2;
            _clientActionsBar.RowCount = 1;
            _clientActionsBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 0F));
            _clientActionsBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _clientActionsBar.Margin = new Padding(0, 4, 0, 0);

            _installMissingClientsButton = MakeButton("Install missing", ButtonKind.Primary);
            _installMissingClientsButton.Dock = DockStyle.Fill;
            _installMissingClientsButton.Margin = new Padding(0, 0, 6, 0);
            _installMissingClientsButton.Visible = false;
            _clientActionsBar.Controls.Add(_installMissingClientsButton, 0, 0);

            _refreshButton = MakeButton("Refresh status", ButtonKind.Neutral);
            _refreshButton.Dock = DockStyle.Fill;
            _refreshButton.Margin = new Padding(0);
            _clientActionsBar.Controls.Add(_refreshButton, 1, 0);

            layout.Controls.Add(_clientActionsBar, 0, row);

            panel.Controls.Add(layout);
            return panel;
        }

        private Panel BuildSetupPanel()
        {
            Panel panel = SurfacePanel();

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(20, 12, 20, 14);
            layout.ColumnCount = 1;
            layout.RowCount = 9;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 67F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43F));

            TableLayoutPanel headingRow = new TableLayoutPanel();
            headingRow.Dock = DockStyle.Fill;
            headingRow.ColumnCount = 2;
            headingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            headingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
            headingRow.Margin = new Padding(0);
            headingRow.Controls.Add(SectionHeading("Gateway access"), 0, 0);

            _keyState = new Label();
            _keyState.Dock = DockStyle.Fill;
            _keyState.TextAlign = ContentAlignment.MiddleRight;
            _keyState.AutoEllipsis = true;
            _keyState.ForeColor = Muted;
            _keyState.Text = "Not tested";
            headingRow.Controls.Add(_keyState, 1, 0);
            layout.Controls.Add(headingRow, 0, 0);

            TableLayoutPanel keyArea = new TableLayoutPanel();
            keyArea.Dock = DockStyle.Fill;
            keyArea.ColumnCount = 2;
            keyArea.RowCount = 2;
            keyArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            keyArea.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82F));
            keyArea.RowStyles.Add(new RowStyle(SizeType.Absolute, 23F));
            keyArea.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            keyArea.Margin = new Padding(0);

            Label keyLabel = FieldLabel("API key");
            keyArea.Controls.Add(keyLabel, 0, 0);
            keyArea.SetColumnSpan(keyLabel, 2);

            _keyBox = new TextBox();
            _keyBox.Dock = DockStyle.Fill;
            _keyBox.Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point);
            _keyBox.UseSystemPasswordChar = true;
            _keyBox.Margin = new Padding(0, 2, 10, 1);
            _keyBox.BorderStyle = BorderStyle.FixedSingle;
            keyArea.Controls.Add(_keyBox, 0, 1);

            _showKey = new CheckBox();
            _showKey.Dock = DockStyle.Fill;
            _showKey.Text = "Show";
            _showKey.ForeColor = Ink;
            _showKey.Margin = new Padding(0, 1, 0, 0);
            keyArea.Controls.Add(_showKey, 1, 1);
            layout.Controls.Add(keyArea, 0, 1);

            Label modelHeading = FieldLabel("Models returned by gateway");
            modelHeading.TextAlign = ContentAlignment.BottomLeft;
            layout.Controls.Add(modelHeading, 0, 2);

            TableLayoutPanel models = new TableLayoutPanel();
            models.Dock = DockStyle.Fill;
            models.ColumnCount = 2;
            models.RowCount = 2;
            models.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, ClaudeEnabled ? 50F : 0F));
            models.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, ClaudeEnabled ? 50F : 100F));
            models.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            models.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            models.Margin = new Padding(0, 0, 0, 0);

            Label claudeLabel = FieldLabel("Claude");
            claudeLabel.Margin = new Padding(0, 0, 6, 0);
            claudeLabel.Visible = ClaudeEnabled;
            models.Controls.Add(claudeLabel, 0, 0);
            Label codexLabel = FieldLabel(ClaudeEnabled ? "Codex" : "Codex model (GPT or Gemini)");
            codexLabel.Margin = new Padding(ClaudeEnabled ? 6 : 0, 0, 0, 0);
            models.Controls.Add(codexLabel, 1, 0);

            _claudeModel = ModelCombo();
            _claudeModel.Margin = new Padding(0, 1, 6, 0);
            _claudeModel.Visible = ClaudeEnabled;
            models.Controls.Add(_claudeModel, 0, 1);
            _codexModel = ModelCombo();
            _codexModel.Margin = new Padding(ClaudeEnabled ? 6 : 0, 1, 0, 0);
            models.Controls.Add(_codexModel, 1, 1);
            layout.Controls.Add(models, 0, 3);

            _selectedTargetsLabel = new Label();
            _selectedTargetsLabel.Dock = DockStyle.Fill;
            _selectedTargetsLabel.AutoEllipsis = true;
            _selectedTargetsLabel.TextAlign = ContentAlignment.MiddleLeft;
            _selectedTargetsLabel.Font = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            _selectedTargetsLabel.ForeColor = Ink;
            _selectedTargetsLabel.Margin = new Padding(0, 3, 0, 0);
            layout.Controls.Add(_selectedTargetsLabel, 0, 4);

            _installMissing = new CheckBox();
            _installMissing.Dock = DockStyle.Fill;
            _installMissing.Text = "Check for missing apps and let me pick what to install";
            _installMissing.Checked = true;
            _installMissing.ForeColor = Ink;
            _installMissing.Margin = new Padding(0, 5, 0, 0);
            layout.Controls.Add(_installMissing, 0, 5);

            Label hint = FieldLabel("Tick tools in Clients on the left to choose what to configure. Claude, GPT, and Gemini keys are all supported.");
            hint.Font = new Font("Segoe UI", 8.2F, FontStyle.Regular, GraphicsUnit.Point);
            hint.TextAlign = ContentAlignment.TopLeft;
            layout.Controls.Add(hint, 0, 6);

            TableLayoutPanel primaryActions = new TableLayoutPanel();
            primaryActions.Dock = DockStyle.Bottom;
            primaryActions.Height = 43;
            primaryActions.ColumnCount = 2;
            primaryActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36F));
            primaryActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64F));
            primaryActions.Margin = new Padding(0);

            _testButton = MakeButton("Test key", ButtonKind.Neutral);
            _testButton.Dock = DockStyle.Fill;
            _testButton.Margin = new Padding(0, 0, 8, 0);
            primaryActions.Controls.Add(_testButton, 0, 0);

            _setupButton = MakeButton("Set up selected", ButtonKind.Primary);
            _setupButton.Dock = DockStyle.Fill;
            _setupButton.Margin = new Padding(0);
            primaryActions.Controls.Add(_setupButton, 1, 0);
            layout.Controls.Add(primaryActions, 0, 8);

            panel.Controls.Add(layout);
            return panel;
        }

        private Panel BuildLogPanel()
        {
            Panel panel = SurfacePanel();

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(16, 10, 16, 12);
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 5F));

            TableLayoutPanel bar = new TableLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.ColumnCount = 5;
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126F));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126F));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126F));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62F));
            bar.Margin = new Padding(0);
            bar.Controls.Add(SectionHeading("Activity"), 0, 0);

            _installButton = MakeButton("Install selected", ButtonKind.Compact);
            _installButton.Dock = DockStyle.Fill;
            _installButton.Margin = new Padding(4, 0, 4, 5);
            bar.Controls.Add(_installButton, 1, 0);

            _restoreButton = MakeButton("Restore latest", ButtonKind.Compact);
            _restoreButton.Dock = DockStyle.Fill;
            _restoreButton.Margin = new Padding(4, 0, 4, 5);
            bar.Controls.Add(_restoreButton, 2, 0);

            _resetButton = MakeButton("Reset to default", ButtonKind.Compact);
            _resetButton.Dock = DockStyle.Fill;
            _resetButton.Margin = new Padding(4, 0, 4, 5);
            bar.Controls.Add(_resetButton, 3, 0);

            _clearLogButton = MakeButton("Clear", ButtonKind.Compact);
            _clearLogButton.Dock = DockStyle.Fill;
            _clearLogButton.Margin = new Padding(4, 0, 0, 5);
            bar.Controls.Add(_clearLogButton, 4, 0);
            layout.Controls.Add(bar, 0, 0);

            _log = new RichTextBox();
            _log.Dock = DockStyle.Fill;
            _log.ReadOnly = true;
            _log.BorderStyle = BorderStyle.None;
            _log.BackColor = Color.FromArgb(250, 250, 249);
            _log.ForeColor = Color.FromArgb(57, 62, 65);
            _log.Font = new Font("Consolas", 8.7F, FontStyle.Regular, GraphicsUnit.Point);
            _log.DetectUrls = false;
            _log.Margin = new Padding(0, 2, 0, 6);
            layout.Controls.Add(_log, 0, 1);

            _progress = new ProgressBar();
            _progress.Dock = DockStyle.Fill;
            _progress.Style = ProgressBarStyle.Marquee;
            _progress.MarqueeAnimationSpeed = 28;
            _progress.Visible = false;
            _progress.Margin = new Padding(0);
            layout.Controls.Add(_progress, 0, 2);

            panel.Controls.Add(layout);
            return panel;
        }

        private void WireEvents()
        {
            Shown += async delegate
            {
                LoadExistingCredential();
                LoadConfiguredModels();
                Log("Ready. Gateway: " + AppPaths.BaseUrl);
                if (_initialInput != null)
                {
                    _keyBox.Text = _initialInput;
                    _keyBox.SelectionStart = _keyBox.TextLength;
                    _modelLoadTimer.Stop();
                    SetKeyState("Key from link", Success);
                    Log("Opened from link with an API key.");
                }
                await RefreshStatusAsync(_initialInput == null);
                if (_initialInput != null)
                {
                    await SetupSelectedAsync();
                }
            };

            _showKey.CheckedChanged += delegate
            {
                _keyBox.UseSystemPasswordChar = !_showKey.Checked;
            };

            _keyBox.TextChanged += delegate
            {
                if (!_busy)
                {
                    _modelLoadVersion++;
                    _modelLoadTimer.Stop();
                    string key = _keyBox.Text.Trim();
                    if (!string.Equals(key, _loadedModelsKey, StringComparison.Ordinal))
                    {
                        _loadedModelsKey = null;
                        _lastModels = null;
                        ClearModels();
                    }
                    if (LooksLikeApiKey(key))
                    {
                        SetKeyState("Testing key...", Muted);
                        _modelLoadTimer.Start();
                    }
                    else
                    {
                        SetKeyState("Not tested", Muted);
                    }
                }
            };

            WireClientRow(_claudeCodeStatus, "Claude Code");
            WireClientRow(_codexStatus, "Codex CLI");
            WireClientRow(_claudeDesktopStatus, "Claude Desktop");
            WireClientRow(_chatGptStatus, "ChatGPT app");
            _installMissingClientsButton.Click += async delegate { await InstallMissingClientsAsync(); };
            _refreshButton.Click += async delegate { await RefreshStatusAsync(true); };
            _testButton.Click += async delegate { await TestKeyAsync(); };
            _setupButton.Click += async delegate { await SetupSelectedAsync(); };
            _installButton.Click += async delegate { await InstallMissingAsync(); };
            _restoreButton.Click += async delegate { await RestoreLatestAsync(); };
            _resetButton.Click += async delegate { await ResetToDefaultAsync(); };
            _clearLogButton.Click += delegate { _log.Clear(); };

            KeyDown += async delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode == Keys.Enter && args.Control)
                {
                    args.SuppressKeyPress = true;
                    await SetupSelectedAsync();
                }
            };
        }

        private void WireClientRow(StatusDisplay row, string clientName)
        {
            row.SelectionChanged += delegate
            {
                if (!_updatingTargets)
                {
                    _targetsManuallyChanged = true;
                }
                UpdateTargetControls();
            };
            row.InstallRequested += async delegate
            {
                await InstallSingleClientAsync(clientName);
            };
        }

        private bool SelectedClaudeCode
        {
            get { return ClaudeEnabled && _claudeCodeStatus != null && _claudeCodeStatus.Selected; }
        }

        private bool SelectedClaudeDesktop
        {
            get { return ClaudeEnabled && _claudeDesktopStatus != null && _claudeDesktopStatus.Selected; }
        }

        private bool SelectedCodexCli
        {
            get { return _codexStatus != null && _codexStatus.Selected; }
        }

        private bool SelectedChatGpt
        {
            get { return _chatGptStatus != null && _chatGptStatus.Selected; }
        }

        private bool SelectedClaude
        {
            get { return SelectedClaudeCode || SelectedClaudeDesktop; }
        }

        private bool SelectedCodex
        {
            get { return SelectedCodexCli || SelectedChatGpt; }
        }

        private void LoadExistingCredential()
        {
            string key = ConfigManager.FindExistingKey();
            if (!string.IsNullOrWhiteSpace(key))
            {
                _keyBox.Text = key;
                _keyBox.SelectionStart = _keyBox.TextLength;
                _modelLoadTimer.Stop();
                SetKeyState(CredentialStore.Exists ? "Saved key loaded" : "Existing key found", Success);
            }
        }

        private void LoadConfiguredModels()
        {
            if (ConfigManager.IsClaudeConfigured())
            {
                LoadConfiguredModel(_claudeModel, ConfigManager.GetConfiguredClaudeModel());
            }
            if (ConfigManager.IsCodexConfigured())
            {
                LoadConfiguredModel(_codexModel, ConfigManager.GetConfiguredCodexModel());
            }
        }

        private static void LoadConfiguredModel(ComboBox combo, string model)
        {
            if (string.IsNullOrWhiteSpace(model))
            {
                return;
            }
            combo.Items.Clear();
            combo.Items.Add(model);
            combo.SelectedIndex = 0;
        }

        private static bool LooksLikeApiKey(string key)
        {
            return !string.IsNullOrWhiteSpace(key) && key.Trim().Length >= 12;
        }

        private bool IsAutoTestCurrent(int version, string key)
        {
            return !IsDisposed &&
                   version == _modelLoadVersion &&
                   !_busy &&
                   string.Equals(_keyBox.Text.Trim(), key, StringComparison.Ordinal);
        }

        private async Task AutoTestKeyAsync(bool force)
        {
            if (_busy)
            {
                return;
            }

            string key = _keyBox.Text.Trim();
            if (!LooksLikeApiKey(key))
            {
                return;
            }
            if (!force && string.Equals(key, _loadedModelsKey, StringComparison.Ordinal))
            {
                return;
            }

            int version = ++_modelLoadVersion;
            SetKeyState("Checking models...", Muted);
            try
            {
                Log("Checking available models...");
                GatewayCheckResult models = await GatewayClient.CheckAsync(key, null, null, false);
                if (!IsAutoTestCurrent(version, key))
                {
                    return;
                }

                if (!models.ModelsOk)
                {
                    ClearModels();
                    _loadedModelsKey = null;
                    SetKeyState("Connection failed", Accent);
                    Log("Gateway check failed: " + models.ModelsMessage);
                    return;
                }

                _loadedModelsKey = key;
                _lastModels = models.Models.ToList();
                PopulateModels(models.Models);
                SyncAutoSelection();
                Log(models.ModelsMessage + ".");

                bool setupClaude = SelectedClaude;
                bool setupCodex = SelectedCodex;
                if (!setupClaude && !setupCodex)
                {
                    SetKeyState(models.ModelsMessage, Muted);
                    return;
                }

                string claude = setupClaude
                    ? SelectedModel(_claudeModel, ModelSelector.PickClaude(models.Models))
                    : null;
                string codex = setupCodex
                    ? SelectedModel(_codexModel, ModelSelector.PickCodex(models.Models))
                    : null;
                SetKeyState("Testing key...", Muted);
                Log(setupClaude && setupCodex
                    ? "Testing Messages and Responses endpoints..."
                    : setupClaude
                        ? "Testing the Messages endpoint..."
                        : "Testing the Responses endpoint...");

                GatewayCheckResult verified = await GatewayClient.FindCompatibleModelsAsync(
                    key,
                    models.Models,
                    claude,
                    codex,
                    setupClaude,
                    setupCodex);
                if (!IsAutoTestCurrent(version, key))
                {
                    return;
                }

                if (setupClaude &&
                    string.Equals(Convert.ToString(_claudeModel.SelectedItem), claude, StringComparison.OrdinalIgnoreCase))
                {
                    SelectComboValue(_claudeModel, verified.ClaudeModel);
                }
                if (setupCodex &&
                    string.Equals(Convert.ToString(_codexModel.SelectedItem), codex, StringComparison.OrdinalIgnoreCase))
                {
                    SelectComboValue(_codexModel, verified.CodexModel);
                }

                if (verified.AllOk)
                {
                    SetKeyState("Key verified", Success);
                    if (setupClaude)
                    {
                        Log("Claude API: " + verified.ClaudeMessage + ".");
                    }
                    if (setupCodex)
                    {
                        Log("Responses API: " + verified.CodexMessage + ".");
                    }
                    await ShowKeyStatusAsync(key, version);
                }
                else
                {
                    SetKeyState("Protocol test failed", Accent);
                    Log("Protocol test failed: " + verified.Summary);
                }
            }
            catch (Exception ex)
            {
                if (!IsAutoTestCurrent(version, key))
                {
                    return;
                }
                SetKeyState("Connection failed", Accent);
                Log("Gateway check failed: " + ex.Message);
            }
        }

        private async Task<GatewayCheckResult> TestKeyAsync()
        {
            if (_busy)
            {
                return null;
            }

            if (!SelectedClaude && !SelectedCodex)
            {
                MessageBox.Show(this, NothingSelectedMessage, "Nothing selected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }

            string key = _keyBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                MessageBox.Show(this, "Enter a NgHuy API key first.", "NgHuy API", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _keyBox.Focus();
                return null;
            }

            SetBusy(true, "Testing gateway...");
            try
            {
                Log("Checking available models...");
                GatewayCheckResult models = await GatewayClient.CheckAsync(key, null, null, false);
                if (!models.ModelsOk)
                {
                    SetKeyState("Connection failed", Accent);
                    Log("Gateway check failed: " + models.ModelsMessage);
                    MessageBox.Show(this, models.ModelsMessage, "Gateway check failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return models;
                }

                _loadedModelsKey = key;
                _lastModels = models.Models.ToList();
                PopulateModels(models.Models);
                SyncAutoSelection();
                Log(models.ModelsMessage + ".");

                bool setupClaudeCode = SelectedClaudeCode;
                bool setupClaudeDesktop = SelectedClaudeDesktop;
                bool setupCodexCli = SelectedCodexCli;
                bool setupChatGpt = SelectedChatGpt;
                bool setupClaude = setupClaudeCode || setupClaudeDesktop;
                bool setupCodex = setupCodexCli || setupChatGpt;
                string claude = setupClaude
                    ? SelectedModel(_claudeModel, ModelSelector.PickClaude(models.Models))
                    : null;
                string codex = setupCodex
                    ? SelectedModel(_codexModel, ModelSelector.PickCodex(models.Models))
                    : null;
                Log(setupClaude && setupCodex
                    ? "Testing Messages and Responses endpoints..."
                    : setupClaude
                        ? "Testing the Messages endpoint..."
                        : "Testing the Responses endpoint...");
                models = await GatewayClient.FindCompatibleModelsAsync(
                    key,
                    models.Models,
                    claude,
                    codex,
                    setupClaude,
                    setupCodex);
                if (setupClaude)
                {
                    SelectComboValue(_claudeModel, models.ClaudeModel);
                }
                if (setupCodex)
                {
                    SelectComboValue(_codexModel, models.CodexModel);
                }

                if (models.AllOk)
                {
                    SetKeyState("Key verified", Success);
                    if (setupClaude)
                    {
                        Log("Claude API: " + models.ClaudeMessage + ".");
                    }
                    if (setupCodex)
                    {
                        Log("Responses API: " + models.CodexMessage + ".");
                    }
                    await ShowKeyStatusAsync(key);
                    if (_installMissing.Checked)
                    {
                        await OfferInstallAsync(setupClaudeCode, setupClaudeDesktop, setupCodexCli, setupChatGpt);
                    }
                }
                else
                {
                    SetKeyState("Protocol test failed", Accent);
                    Log("Protocol test failed: " + models.Summary);
                    MessageBox.Show(this, models.Summary, "Gateway check failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }

                return models;
            }
            catch (Exception ex)
            {
                SetKeyState("Connection failed", Accent);
                Log("Gateway check failed: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Gateway check failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return null;
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task SetupSelectedAsync()
        {
            if (_busy)
            {
                return;
            }

            if (!SelectedClaude && !SelectedCodex)
            {
                MessageBox.Show(this, NothingSelectedMessage, "Nothing selected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string key = _keyBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                MessageBox.Show(this, "Enter a NgHuy API key first.", "NgHuy API", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _keyBox.Focus();
                return;
            }

            SetBusy(true, "Setting up clients...");
            try
            {
                Log("Reading models from gateway...");
                GatewayCheckResult first = await GatewayClient.CheckAsync(key, null, null, false);
                if (!first.ModelsOk)
                {
                    throw new InvalidOperationException(first.ModelsMessage);
                }
                _loadedModelsKey = key;
                _lastModels = first.Models.ToList();
                PopulateModels(first.Models);
                SyncAutoSelection();

                bool setupClaudeCode = SelectedClaudeCode;
                bool setupClaudeDesktop = SelectedClaudeDesktop;
                bool setupCodexCli = SelectedCodexCli;
                bool setupChatGpt = SelectedChatGpt;
                bool setupClaude = setupClaudeCode || setupClaudeDesktop;
                bool setupCodex = setupCodexCli || setupChatGpt;
                string claude = setupClaude
                    ? SelectedModel(_claudeModel, ModelSelector.PickClaude(first.Models))
                    : null;
                string codex = setupCodex
                    ? SelectedModel(_codexModel, ModelSelector.PickCodex(first.Models))
                    : null;
                if ((setupClaude && string.IsNullOrWhiteSpace(claude)) ||
                    (setupCodex && string.IsNullOrWhiteSpace(codex)))
                {
                    throw new InvalidOperationException("The key does not expose a compatible model for the selected setup target.");
                }

                if (setupClaude)
                {
                    Log("Validating Claude model " + claude + "...");
                }
                if (setupCodex)
                {
                    Log("Validating Codex model " + codex + "...");
                }
                GatewayCheckResult check = await GatewayClient.FindCompatibleModelsAsync(
                    key,
                    first.Models,
                    claude,
                    codex,
                    setupClaude,
                    setupCodex);
                if (!check.AllOk)
                {
                    throw new InvalidOperationException(check.Summary);
                }
                claude = check.ClaudeModel;
                codex = check.CodexModel;
                if (setupClaude)
                {
                    SelectComboValue(_claudeModel, claude);
                }
                if (setupCodex)
                {
                    SelectComboValue(_codexModel, codex);
                }
                SetKeyState("Key verified", Success);

                bool installSuccess = true;
                if (_installMissing.Checked)
                {
                    installSuccess = await OfferInstallAsync(setupClaudeCode, setupClaudeDesktop, setupCodexCli, setupChatGpt);
                }

                Log("Writing encrypted credential and client configuration...");
                ApplyResult applied = await Task.Run(delegate
                {
                    return ConfigManager.Apply(
                        key,
                        claude,
                        codex,
                        check.Models,
                        setupClaudeCode,
                        setupClaudeDesktop,
                        setupCodex);
                });
                if (setupClaudeCode)
                {
                    Log("Claude Code configured.");
                }
                if (setupClaudeDesktop)
                {
                    Log("Claude Desktop: " + applied.ClaudeDesktopMessage);
                }
                if (setupCodexCli && setupChatGpt)
                {
                    Log("Codex CLI and ChatGPT Codex mode configured.");
                }
                else if (setupCodexCli)
                {
                    Log("Codex CLI configured (shared with ChatGPT Codex mode).");
                }
                else if (setupChatGpt)
                {
                    Log("ChatGPT Codex mode configured (shared with Codex CLI).");
                }
                Log("Encrypted backup: " + applied.BackupDirectory);

                await RefreshStatusCoreAsync();
                await ShowKeyStatusAsync(key);
                SetOverall("Setup complete", installSuccess ? Success : Warning);
                string successMessage = BuildSetupCompleteMessage(
                    setupClaudeCode,
                    setupClaudeDesktop,
                    setupCodexCli,
                    setupChatGpt,
                    codex);
                MessageBox.Show(
                    this,
                    installSuccess
                        ? successMessage
                        : "Configuration completed. One app still needs a click to finish installing - see Activity for details.",
                    "NgHuy API",
                    MessageBoxButtons.OK,
                    installSuccess ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                SetOverall("Setup failed", Accent);
                Log("Setup failed: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Setup failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private static string BuildSetupCompleteMessage(
            bool claudeCode,
            bool claudeDesktop,
            bool codexCli,
            bool chatGpt,
            string codexModel)
        {
            List<string> configured = new List<string>();
            if (claudeCode)
            {
                configured.Add("Claude Code");
            }
            if (claudeDesktop)
            {
                configured.Add("Claude Desktop");
            }
            if (codexCli)
            {
                configured.Add("Codex CLI");
            }
            if (chatGpt)
            {
                configured.Add("ChatGPT app");
            }

            List<string> restart = new List<string>();
            if (claudeDesktop)
            {
                restart.Add("Claude Desktop");
            }
            if (chatGpt)
            {
                restart.Add("ChatGPT");
            }

            string summary = "Setup completed for " + string.Join(", ", configured.ToArray()) + ".";
            if (restart.Count > 0)
            {
                summary += " Restart " + string.Join(" and ", restart.ToArray()) + " before using the new configuration.";
            }
            else if (codexCli && !string.IsNullOrWhiteSpace(codexModel))
            {
                summary += " Run `codex` in a new terminal (" + codexModel + ").";
            }
            return summary;
        }

        /// <summary>Shows package, remaining credit and expiry of the key from the public check endpoint.</summary>
        private Task ShowKeyStatusAsync(string key)
        {
            return ShowKeyStatusAsync(key, null);
        }

        private async Task ShowKeyStatusAsync(string key, int? expectedVersion)
        {
            try
            {
                KeyStatus status = await KeyStatusClient.CheckAsync(key);
                if (expectedVersion.HasValue && !IsAutoTestCurrent(expectedVersion.Value, key))
                {
                    return;
                }
                Log("Key status: " + status.ShortSummary + ".");
                SetKeyState(status.ShortSummary, status.Active ? Success : Warning);
            }
            catch (Exception ex)
            {
                if (expectedVersion.HasValue && !IsAutoTestCurrent(expectedVersion.Value, key))
                {
                    return;
                }
                Log("Key status unavailable: " + ex.Message);
            }
        }

        private async Task InstallMissingAsync()
        {
            if (_busy)
            {
                return;
            }

            bool installClaudeCode = SelectedClaudeCode;
            bool installClaudeDesktop = SelectedClaudeDesktop;
            bool installCodexCli = SelectedCodexCli;
            bool installChatGpt = SelectedChatGpt;
            if (!installClaudeCode && !installClaudeDesktop && !installCodexCli && !installChatGpt)
            {
                MessageBox.Show(this, NothingSelectedMessage, "Nothing selected", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            SetBusy(true, "Installing missing clients...");
            try
            {
                bool ok = await OfferInstallAsync(installClaudeCode, installClaudeDesktop, installCodexCli, installChatGpt);
                SetOverall(ok ? "Clients ready" : "Installation incomplete", ok ? Success : Warning);
            }
            catch (Exception ex)
            {
                Log("Installation failed: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Installation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task InstallMissingClientsAsync()
        {
            if (_busy)
            {
                return;
            }

            SetBusy(true, "Installing missing clients...");
            try
            {
                bool ok = await OfferInstallAsync(ClaudeEnabled, ClaudeEnabled, true, true);
                SetOverall(ok ? "Clients ready" : "Installation incomplete", ok ? Success : Warning);
            }
            catch (Exception ex)
            {
                Log("Installation failed: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Installation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task InstallSingleClientAsync(string clientName)
        {
            if (_busy)
            {
                return;
            }

            SetBusy(true, "Installing " + clientName + "...");
            try
            {
                InstallResult result = await InstallManager.InstallMissingAsync(
                    Log,
                    string.Equals(clientName, "Claude Code", StringComparison.OrdinalIgnoreCase),
                    string.Equals(clientName, "Claude Desktop", StringComparison.OrdinalIgnoreCase),
                    string.Equals(clientName, "Codex CLI", StringComparison.OrdinalIgnoreCase),
                    string.Equals(clientName, "ChatGPT app", StringComparison.OrdinalIgnoreCase));
                await RefreshStatusCoreAsync();
                SelectInstalledClientRow(clientName);
                SetOverall(
                    result.Success ? clientName + " ready" : "Installation incomplete",
                    result.Success ? Success : Warning);
            }
            catch (Exception ex)
            {
                Log("Installation failed: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Installation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private void SelectInstalledClientRow(string clientName)
        {
            StatusDisplay row = null;
            if (string.Equals(clientName, "Claude Code", StringComparison.OrdinalIgnoreCase))
            {
                row = _claudeCodeStatus;
            }
            else if (string.Equals(clientName, "Claude Desktop", StringComparison.OrdinalIgnoreCase))
            {
                row = _claudeDesktopStatus;
            }
            else if (string.Equals(clientName, "Codex CLI", StringComparison.OrdinalIgnoreCase))
            {
                row = _codexStatus;
            }
            else if (string.Equals(clientName, "ChatGPT app", StringComparison.OrdinalIgnoreCase))
            {
                row = _chatGptStatus;
            }

            if (row != null && row.Installed)
            {
                _updatingTargets = true;
                try
                {
                    row.Selected = true;
                }
                finally
                {
                    _updatingTargets = false;
                }
                UpdateTargetControls();
            }
        }

        /// <summary>
        /// Detects which selected clients are missing, tells the customer, lets them tick what to
        /// install, installs it and refreshes the status. Returns false only when an install the
        /// customer asked for did not finish (a skipped install is not a failure).
        /// </summary>
        private async Task<bool> OfferInstallAsync(
            bool wantClaudeCode,
            bool wantClaudeDesktop,
            bool wantCodexCli,
            bool wantChatGpt)
        {
            ClientStatus status = await Task.Run(delegate { return SystemDetector.Detect(); });
            List<InstallChoice> missing = new List<InstallChoice>();
            if (wantCodexCli && !status.CodexCli.Installed)
            {
                missing.Add(new InstallChoice("Codex CLI", "Codex CLI (terminal) - downloaded automatically, no Node.js needed"));
            }
            if (wantChatGpt && !status.ChatGptDesktop.Installed)
            {
                missing.Add(new InstallChoice("ChatGPT app", "ChatGPT app with Codex mode - from the Microsoft Store"));
            }
            if (wantClaudeCode && !status.ClaudeCode.Installed)
            {
                missing.Add(new InstallChoice("Claude Code", "Claude Code (terminal)"));
            }
            if (wantClaudeDesktop && !status.ClaudeDesktop.Installed)
            {
                missing.Add(new InstallChoice("Claude Desktop", "Claude Desktop app"));
            }

            if (missing.Count == 0)
            {
                Log("All selected apps are already installed.");
                return true;
            }

            Log("Not installed yet: " + string.Join(", ", missing.Select(delegate(InstallChoice choice) { return choice.Name; }).ToArray()) + ".");
            List<string> picked;
            using (InstallChoiceDialog dialog = new InstallChoiceDialog(missing))
            {
                picked = dialog.ShowDialog(this) == DialogResult.OK ? dialog.Selected : new List<string>();
            }
            if (picked.Count == 0)
            {
                Log("Installation skipped by the user. You can install later with the Install button.");
                return true;
            }

            InstallResult result = await InstallManager.InstallMissingAsync(
                Log,
                picked.Contains("Claude Code"),
                picked.Contains("Claude Desktop"),
                picked.Contains("Codex CLI"),
                picked.Contains("ChatGPT app"));
            await RefreshStatusCoreAsync();
            foreach (string name in picked)
            {
                SelectInstalledClientRow(name);
            }
            return result.Success;
        }

        private async Task RestoreLatestAsync()
        {
            if (_busy)
            {
                return;
            }

            DialogResult confirmation = MessageBox.Show(
                this,
                "Restore Claude, Codex, credential, and Claude Desktop policy from the latest backup?",
                "Restore latest backup",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirmation != DialogResult.Yes)
            {
                return;
            }

            SetBusy(true, "Restoring backup...");
            bool restoredOk = false;
            try
            {
                string restored = await Task.Run(delegate { return ConfigManager.RestoreLatestBackup(); });
                Log("Restored: " + restored);
                _loadedModelsKey = null;
                _lastModels = null;
                _targetsManuallyChanged = false;
                ClearModels();
                LoadExistingCredential();
                LoadConfiguredModels();
                await RefreshStatusCoreAsync();
                SetOverall("Backup restored", Success);
                restoredOk = true;
            }
            catch (Exception ex)
            {
                Log("Restore failed: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Restore failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false, null);
            }

            if (restoredOk && LooksLikeApiKey(_keyBox.Text.Trim()))
            {
                await AutoTestKeyAsync(true);
            }
        }

        private async Task ResetToDefaultAsync()
        {
            if (_busy)
            {
                return;
            }

            DialogResult confirmation = MessageBox.Show(
                this,
                "Remove the NgHuy API configuration from Codex CLI and the ChatGPT app (and Claude, if it was set up) and go back to their default settings?\n\nThe apps stay installed and will use your own login again. The saved key is deleted. A backup is kept, so Restore latest can bring NgHuy API back.",
                "Reset to default",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirmation != DialogResult.Yes)
            {
                return;
            }

            SetBusy(true, "Resetting to default...");
            try
            {
                string backup = await Task.Run(delegate { return ConfigManager.ResetToDefault(); });
                Log("NgHuy API configuration removed. Backup: " + backup);
                _loadedModelsKey = null;
                _lastModels = null;
                _targetsManuallyChanged = false;
                ClearModels();
                _keyBox.Text = string.Empty;
                SetKeyState("Not tested", Muted);
                await RefreshStatusCoreAsync();
                SetOverall("Default settings restored", Success);
                MessageBox.Show(this, "Done. Codex CLI and the ChatGPT app are back to their default settings. Restart the ChatGPT app before signing in.", "Reset to default", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log("Reset failed: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Reset failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false, null);
            }
        }

        private async Task RefreshStatusAsync(bool refreshModels)
        {
            if (_busy)
            {
                return;
            }

            SetBusy(true, "Refreshing status...");
            try
            {
                await RefreshStatusCoreAsync();
                Log("Client status refreshed.");
            }
            finally
            {
                SetBusy(false, null);
            }

            if (refreshModels && LooksLikeApiKey(_keyBox.Text.Trim()))
            {
                await AutoTestKeyAsync(true);
            }
        }

        private async Task RefreshStatusCoreAsync()
        {
            ClientStatus status = await Task.Run(delegate { return SystemDetector.Detect(); });
            _lastDetection = status;
            SetDetection(_claudeCodeStatus, status.ClaudeCode);
            SetDetection(_codexStatus, status.CodexCli);
            SetDetection(_claudeDesktopStatus, status.ClaudeDesktop);
            SetDetection(_chatGptStatus, status.ChatGptDesktop);

            bool anyMissing = !status.CodexCli.Installed ||
                              !status.ChatGptDesktop.Installed ||
                              (ClaudeEnabled && (!status.ClaudeCode.Installed || !status.ClaudeDesktop.Installed));
            bool noneInstalled = !status.CodexCli.Installed &&
                                 !status.ChatGptDesktop.Installed &&
                                 (!ClaudeEnabled || (!status.ClaudeCode.Installed && !status.ClaudeDesktop.Installed));
            UpdateClientActionsBar(anyMissing, noneInstalled);
            SyncAutoSelection();

            bool claude = ConfigManager.IsClaudeConfigured();
            bool codex = ConfigManager.IsCodexConfigured();
            bool desktop = ConfigManager.IsClaudeDesktopConfigured();
            bool credential = CredentialStore.IsReadable;
            if (!ClaudeEnabled)
            {
                SetOverall(
                    codex && credential ? "Codex configuration active" : "Configuration not applied",
                    codex && credential ? Success : Neutral);
            }
            else if (claude && codex && desktop && credential)
            {
                SetOverall("Gateway configuration active", Success);
            }
            else if (claude && desktop && !codex && credential)
            {
                SetOverall("Claude configuration active", Success);
            }
            else if (codex && !claude && !desktop && credential)
            {
                SetOverall("Codex configuration active", Success);
            }
            else if ((claude || codex || desktop) && credential)
            {
                SetOverall("Gateway configuration partial", Warning);
            }
            else
            {
                SetOverall("Configuration not applied", Neutral);
            }
        }

        private void UpdateClientActionsBar(bool anyMissing, bool noneInstalled)
        {
            if (_clientActionsBar == null || _installMissingClientsButton == null)
            {
                return;
            }
            _installMissingClientsButton.Text = noneInstalled ? "Install tools" : "Install missing";
            _installMissingClientsButton.Visible = anyMissing;
            _clientActionsBar.ColumnStyles[0].Width = anyMissing ? 50F : 0F;
            _clientActionsBar.ColumnStyles[1].Width = anyMissing ? 50F : 100F;
        }

        private void ClearModels()
        {
            _claudeModel.Items.Clear();
            _codexModel.Items.Clear();
        }

        private void PopulateModels(IEnumerable<string> models)
        {
            string oldClaude = Convert.ToString(_claudeModel.SelectedItem);
            string oldCodex = Convert.ToString(_codexModel.SelectedItem);
            List<string> source = models.ToList();

            FillCombo(_claudeModel, ModelSelector.ClaudeModels(source), oldClaude, ModelSelector.PickClaude(source));
            FillCombo(_codexModel, ModelSelector.CodexModels(source), oldCodex, ModelSelector.PickCodex(source));
        }

        private void SyncAutoSelection()
        {
            if (_targetsManuallyChanged)
            {
                UpdateTargetControls();
                return;
            }

            bool claudeAllowed = ClaudeEnabled &&
                                 (_lastModels == null || ModelSelector.ClaudeModels(_lastModels).Count > 0);
            bool codexAllowed = _lastModels == null || ModelSelector.CodexModels(_lastModels).Count > 0;

            bool selectClaudeCode = claudeAllowed;
            bool selectClaudeDesktop = claudeAllowed;
            if (claudeAllowed && _lastDetection != null &&
                (_lastDetection.ClaudeCode.Installed || _lastDetection.ClaudeDesktop.Installed))
            {
                selectClaudeCode = _lastDetection.ClaudeCode.Installed;
                selectClaudeDesktop = _lastDetection.ClaudeDesktop.Installed;
            }

            bool selectCodexCli = codexAllowed;
            bool selectChatGpt = codexAllowed;
            if (codexAllowed && _lastDetection != null &&
                (_lastDetection.CodexCli.Installed || _lastDetection.ChatGptDesktop.Installed))
            {
                selectCodexCli = _lastDetection.CodexCli.Installed;
                selectChatGpt = _lastDetection.ChatGptDesktop.Installed;
            }

            _updatingTargets = true;
            try
            {
                _claudeCodeStatus.Selected = selectClaudeCode;
                _claudeDesktopStatus.Selected = selectClaudeDesktop;
                _codexStatus.Selected = selectCodexCli;
                _chatGptStatus.Selected = selectChatGpt;
            }
            finally
            {
                _updatingTargets = false;
            }
            UpdateTargetControls();
        }

        private static void FillCombo(ComboBox combo, List<string> values, string oldValue, string preferred)
        {
            combo.BeginUpdate();
            try
            {
                combo.Items.Clear();
                foreach (string value in values)
                {
                    combo.Items.Add(value);
                }

                string selection = values.FirstOrDefault(delegate(string value)
                {
                    return string.Equals(value, oldValue, StringComparison.OrdinalIgnoreCase);
                }) ?? preferred;
                if (selection != null)
                {
                    combo.SelectedItem = values.First(delegate(string value)
                    {
                        return string.Equals(value, selection, StringComparison.OrdinalIgnoreCase);
                    });
                }
                else if (combo.Items.Count > 0)
                {
                    combo.SelectedIndex = 0;
                }
            }
            finally
            {
                combo.EndUpdate();
            }
        }

        private static string SelectedModel(ComboBox combo, string fallback)
        {
            string selected = Convert.ToString(combo.SelectedItem);
            return string.IsNullOrWhiteSpace(selected) ? fallback : selected;
        }

        private static void SelectComboValue(ComboBox combo, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (string.Equals(Convert.ToString(combo.Items[i]), value, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }

        private void SetBusy(bool busy, string state)
        {
            _busy = busy;
            if (busy)
            {
                _modelLoadVersion++;
                if (_modelLoadTimer != null)
                {
                    _modelLoadTimer.Stop();
                }
            }
            _progress.Visible = busy;
            _restoreButton.Enabled = !busy;
            _resetButton.Enabled = !busy;
            _refreshButton.Enabled = !busy;
            _installMissingClientsButton.Enabled = !busy;
            _keyBox.Enabled = !busy;
            _showKey.Enabled = !busy;
            _claudeCodeStatus.SetControlsEnabled(!busy);
            _codexStatus.SetControlsEnabled(!busy);
            _claudeDesktopStatus.SetControlsEnabled(!busy);
            _chatGptStatus.SetControlsEnabled(!busy);
            _installMissing.Enabled = !busy;
            UpdateTargetControls();
            UseWaitCursor = busy;
            if (busy && !string.IsNullOrWhiteSpace(state))
            {
                SetOverall(state, Warning);
            }
        }

        private void UpdateTargetControls()
        {
            bool setupClaude = SelectedClaude;
            bool setupCodex = SelectedCodex;
            bool hasTarget = setupClaude || setupCodex;
            _claudeModel.Enabled = !_busy && setupClaude;
            _codexModel.Enabled = !_busy && setupCodex;
            _setupButton.Enabled = !_busy && hasTarget;
            _testButton.Enabled = !_busy && hasTarget;
            _installButton.Enabled = !_busy && hasTarget;
            if (_selectedTargetsLabel != null)
            {
                List<string> names = new List<string>();
                if (SelectedClaudeCode)
                {
                    names.Add("Claude Code");
                }
                if (SelectedCodexCli)
                {
                    names.Add("Codex CLI");
                }
                if (SelectedClaudeDesktop)
                {
                    names.Add("Claude Desktop");
                }
                if (SelectedChatGpt)
                {
                    names.Add("ChatGPT app");
                }

                if (names.Count > 0)
                {
                    _selectedTargetsLabel.Text = "Set up: " + string.Join(", ", names.ToArray());
                    _selectedTargetsLabel.ForeColor = Ink;
                }
                else
                {
                    _selectedTargetsLabel.Text = "Set up: None - tick tools in Clients on the left";
                    _selectedTargetsLabel.ForeColor = Warning;
                }
            }
        }

        private static string NothingSelectedMessage
        {
            get { return "Tick at least one tool in Clients on the left first."; }
        }

        private void SetKeyState(string text, Color color)
        {
            _keyState.Text = text;
            _keyState.ForeColor = color;
        }

        private void SetOverall(string text, Color color)
        {
            _overallState.Text = text;
            _overallState.ForeColor = color == Success
                ? Color.FromArgb(121, 220, 165)
                : color == Warning
                    ? Color.FromArgb(244, 194, 105)
                    : color == Accent
                        ? Color.FromArgb(255, 151, 157)
                        : Color.FromArgb(210, 214, 216);
        }

        private static void SetDetection(StatusDisplay display, DetectionItem item)
        {
            display.SetStatus(item, item.Installed ? Success : Neutral);
        }

        private void Log(string message)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(Log), message);
                return;
            }

            _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }

        private static Panel SurfacePanel()
        {
            return new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Surface,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private static Label SectionHeading(string text)
        {
            return new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold, GraphicsUnit.Point),
                ForeColor = Ink,
                Text = text,
                Margin = new Padding(0)
            };
        }

        private static Label FieldLabel(string text)
        {
            return new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold, GraphicsUnit.Point),
                ForeColor = Muted,
                Text = text,
                Margin = new Padding(0)
            };
        }

        private static ComboBox ModelCombo()
        {
            return new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Standard,
                BackColor = Color.White,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point),
                IntegralHeight = false,
                DropDownHeight = 210
            };
        }

        private static Button MakeButton(string text, ButtonKind kind)
        {
            Button button = new Button();
            button.Text = text;
            button.Cursor = Cursors.Hand;
            button.FlatStyle = FlatStyle.Flat;
            button.Font = new Font("Segoe UI Semibold", kind == ButtonKind.Compact ? 8.3F : 9F, FontStyle.Bold, GraphicsUnit.Point);
            button.UseVisualStyleBackColor = false;

            if (kind == ButtonKind.Primary)
            {
                button.BackColor = Accent;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = AccentDark;
                button.FlatAppearance.MouseOverBackColor = AccentDark;
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(118, 18, 24);
            }
            else if (kind == ButtonKind.Compact)
            {
                button.BackColor = Color.FromArgb(249, 249, 248);
                button.ForeColor = Ink;
                button.FlatAppearance.BorderColor = Line;
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(238, 240, 240);
            }
            else
            {
                button.BackColor = Color.White;
                button.ForeColor = Ink;
                button.FlatAppearance.BorderColor = Color.FromArgb(177, 182, 184);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(239, 241, 241);
            }

            button.FlatAppearance.BorderSize = 1;
            return button;
        }

        private static Image LoadLogo()
        {
            try
            {
                Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("NgHuyAPI.NgHuy.png");
                if (resource == null)
                {
                    return null;
                }
                using (resource)
                using (Image source = Image.FromStream(resource))
                {
                    return new Bitmap(source);
                }
            }
            catch
            {
                return null;
            }
        }

        private enum ButtonKind
        {
            Primary,
            Neutral,
            Compact
        }
    }

    internal sealed class InstallChoice
    {
        internal InstallChoice(string name, string description)
        {
            Name = name;
            Description = description;
        }

        internal string Name { get; private set; }
        internal string Description { get; private set; }
    }

    /// <summary>Small "these apps are missing, tick what to install" prompt.</summary>
    internal sealed class InstallChoiceDialog : Form
    {
        private readonly List<CheckBox> _boxes = new List<CheckBox>();

        internal InstallChoiceDialog(List<InstallChoice> choices)
        {
            Text = "Apps not installed yet";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            ClientSize = new Size(470, 112 + choices.Count * 30);

            Label intro = new Label();
            intro.AutoSize = false;
            intro.Location = new Point(18, 14);
            intro.Size = new Size(434, 34);
            intro.Text = "These apps are not installed on this PC yet. Tick the ones you want to install now, then NgHuy API will be configured for them.";
            Controls.Add(intro);

            int y = 56;
            foreach (InstallChoice choice in choices)
            {
                CheckBox box = new CheckBox();
                box.AutoSize = false;
                box.Location = new Point(22, y);
                box.Size = new Size(430, 24);
                box.Checked = true;
                box.Text = choice.Description;
                box.Tag = choice.Name;
                Controls.Add(box);
                _boxes.Add(box);
                y += 30;
            }

            Button install = new Button();
            install.Text = "Install selected";
            install.Size = new Size(130, 30);
            install.Location = new Point(ClientSize.Width - 18 - 130, ClientSize.Height - 44);
            install.DialogResult = DialogResult.OK;
            Controls.Add(install);

            Button skip = new Button();
            skip.Text = "Skip for now";
            skip.Size = new Size(110, 30);
            skip.Location = new Point(install.Left - 10 - 110, ClientSize.Height - 44);
            skip.DialogResult = DialogResult.Cancel;
            Controls.Add(skip);

            AcceptButton = install;
            CancelButton = skip;
        }

        internal List<string> Selected
        {
            get
            {
                return _boxes
                    .Where(delegate(CheckBox box) { return box.Checked; })
                    .Select(delegate(CheckBox box) { return Convert.ToString(box.Tag); })
                    .ToList();
            }
        }
    }

    internal sealed class StatusDisplay : Panel
    {
        private readonly CheckBox _select;
        private readonly Panel _indicator;
        private readonly Label _title;
        private readonly Label _value;
        private readonly Button _installButton;
        private bool _installed;

        internal event EventHandler SelectionChanged;
        internal event EventHandler InstallRequested;

        internal StatusDisplay(string name)
        {
            Dock = DockStyle.Fill;
            Margin = new Padding(0);
            BackColor = Color.White;

            _select = new CheckBox();
            _select.AutoSize = false;
            _select.Size = new Size(18, 18);
            _select.Location = new Point(0, 19);
            _select.Checked = true;
            _select.Cursor = Cursors.Hand;
            _select.CheckedChanged += delegate
            {
                EventHandler handler = SelectionChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };
            Controls.Add(_select);

            _indicator = new Panel();
            _indicator.Size = new Size(8, 8);
            _indicator.Location = new Point(22, 24);
            _indicator.BackColor = Color.FromArgb(137, 143, 146);
            Controls.Add(_indicator);

            _installButton = new Button();
            _installButton.Text = "Install";
            _installButton.Cursor = Cursors.Hand;
            _installButton.FlatStyle = FlatStyle.Flat;
            _installButton.Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold, GraphicsUnit.Point);
            _installButton.UseVisualStyleBackColor = false;
            _installButton.BackColor = Color.FromArgb(249, 249, 248);
            _installButton.ForeColor = Color.FromArgb(32, 35, 37);
            _installButton.FlatAppearance.BorderColor = Color.FromArgb(177, 182, 184);
            _installButton.FlatAppearance.BorderSize = 1;
            _installButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(238, 240, 240);
            _installButton.Size = new Size(58, 26);
            _installButton.Visible = false;
            _installButton.Click += delegate
            {
                EventHandler handler = InstallRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };
            Controls.Add(_installButton);

            _title = new Label();
            _title.AutoEllipsis = true;
            _title.Font = new Font("Segoe UI Semibold", 8.7F, FontStyle.Bold, GraphicsUnit.Point);
            _title.ForeColor = Color.FromArgb(47, 51, 53);
            _title.Text = name;
            _title.Cursor = Cursors.Hand;
            _title.Click += delegate { ToggleSelection(); };
            Controls.Add(_title);

            _value = new Label();
            _value.AutoEllipsis = true;
            _value.Font = new Font("Segoe UI", 8F, FontStyle.Regular, GraphicsUnit.Point);
            _value.ForeColor = Color.FromArgb(101, 108, 112);
            _value.Text = "Checking...";
            _value.Cursor = Cursors.Hand;
            _value.Click += delegate { ToggleSelection(); };
            Controls.Add(_value);

            LayoutChildren();
        }

        internal bool Selected
        {
            get { return _select.Checked; }
            set { _select.Checked = value; }
        }

        internal bool Installed
        {
            get { return _installed; }
        }

        internal void SetControlsEnabled(bool enabled)
        {
            _select.Enabled = enabled;
            _installButton.Enabled = enabled;
        }

        internal void SetStatus(DetectionItem item, Color indicator)
        {
            _installed = item != null && item.Installed;
            _value.Text = item == null ? "Unknown" : item.DisplayValue;
            _indicator.BackColor = indicator;
            _installButton.Visible = !_installed;
            LayoutChildren();
        }

        private void ToggleSelection()
        {
            if (_select.Enabled)
            {
                _select.Checked = !_select.Checked;
            }
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_title == null || _value == null || _installButton == null)
            {
                return;
            }

            int h = Height > 0 ? Height : 56;
            int w = Width > 0 ? Width : 268;
            int textLeft = 36;
            int rightEdge = w;

            _select.Location = new Point(0, Math.Max(0, (h - _select.Height) / 2));
            _indicator.Location = new Point(22, Math.Max(0, (h - _indicator.Height) / 2));

            if (_installButton.Visible)
            {
                _installButton.Location = new Point(
                    Math.Max(textLeft, w - _installButton.Width),
                    Math.Max(0, (h - _installButton.Height) / 2));
                rightEdge = _installButton.Left - 6;
            }

            int textWidth = Math.Max(40, rightEdge - textLeft);
            _title.Location = new Point(textLeft, 7);
            _title.Size = new Size(textWidth, 19);
            _value.Location = new Point(textLeft, 28);
            _value.Size = new Size(textWidth, 18);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen line = new Pen(Color.FromArgb(232, 234, 235)))
            {
                e.Graphics.DrawLine(line, 0, Height - 1, Width, Height - 1);
            }
        }
    }
}
