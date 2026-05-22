using System.Drawing;
using System.Net;
using System.Text.RegularExpressions;
using System.ComponentModel;

namespace GeminiCliChatTester;

public partial class Form1 : Form
{
    private sealed record JiraStoryPackage(string HtmlPath, string RelativeHtmlPath, string ReadmePath, string RelativeReadmePath, string AnalysisPath, string RelativeAnalysisPath, string PackageRoot, string StoryKey, string Summary);

    private readonly GeminiCliRunner _runner = new();
    private readonly SalesforceCliService _salesforceCliService = new();
    private readonly GitService _gitService = new();
    private readonly JiraService _jiraService = new();
    private TextBox _repoPathTextBox = null!;
    private ComboBox _approvalModeComboBox = null!;
    private ComboBox _modelComboBox = null!;
    private TextBox _promptTextBox = null!;
    private TextBox _outputTextBox = null!;
    private Button _browseButton = null!;
    private Button _sendButton = null!;
    private ToolStripMenuItem _stopMenuItem = null!;
    private ToolStripMenuItem _authMenuItem = null!;
    private ToolStripMenuItem _quotaMenuItem = null!;
    private ToolStripMenuItem _manageJiraStoryMenuItem = null!;
    private ToolStripMenuItem _selectSalesforceOrgMenuItem = null!;
    private ToolStripMenuItem _reviewGitRepoMenuItem = null!;
    private ToolStripMenuItem _deployGitChangesMenuItem = null!;
    private Label _quotaBadgeLabel = null!;
    private Panel _geminiStatusPanel = null!;
    private RichTextBox _geminiUserLabel = null!;
    private RichTextBox _geminiPlanLabel = null!;
    private RichTextBox _geminiActiveModelLabel = null!;
    private RichTextBox _geminiVersionLabel = null!;
    private RichTextBox _geminiLastUpdatedLabel = null!;
    private RichTextBox _salesforceOrgLabel = null!;
    private Label _statusLabel = null!;
    private PictureBox _processingImage = null!;
    private Panel _salesforceOrgSelectionPanel = null!;
    private ListBox _salesforceOrgListBox = null!;
    private Button _salesforceOrgSelectButton = null!;
    private Button _salesforceOrgCancelButton = null!;
    private Panel _gitReviewPanel = null!;
    private ListBox _gitChangedFilesListBox = null!;
    private RichTextBox _gitDiffViewer = null!;
    private Label _gitReviewBranchLabel = null!;
    private Label _gitReviewStatusLabel = null!;
    private Button _gitReviewRefreshButton = null!;
    private Button _gitReviewCloseButton = null!;
    private Panel _jiraStoryPanel = null!;
    private TextBox _jiraSearchTextBox = null!;
    private TextBox _jiraProjectTextBox = null!;
    private TextBox _jiraSprintTextBox = null!;
    private ComboBox _jiraTypeComboBox = null!;
    private ComboBox _jiraStatusComboBox = null!;
    private ComboBox _jiraLeadConsultantComboBox = null!;
    private DataGridView _jiraStoriesGrid = null!;
    private Label _jiraStatusLabel = null!;
    private Button _jiraLoadButton = null!;
    private Button _jiraCloseButton = null!;
    private ContextMenuStrip _jiraStorySelectionMenu = null!;
    private Panel _jiraStoryPreviewPanel = null!;
    private WebBrowser _jiraStoryPreviewBrowser = null!;
    private Label _jiraStoryPreviewTitleLabel = null!;
    private Button _jiraStoryPreviewCloseButton = null!;
    private Panel _geminiAnalysisPanel = null!;
    private WebBrowser _geminiAnalysisBrowser = null!;
    private Label _geminiAnalysisTitleLabel = null!;
    private Button _geminiAnalysisCloseButton = null!;
    private readonly BindingList<JiraWorkItem> _jiraStories = new();
    private IReadOnlyList<OrgInfo> _loadedSalesforceOrgs = Array.Empty<OrgInfo>();
    private IReadOnlyList<GitChangedFile> _loadedGitChangedFiles = Array.Empty<GitChangedFile>();
    private CancellationTokenSource? _cancellation;
    private string? _selectedSalesforceOrgAlias;
    private bool _isGeminiAuthenticated;

    public Form1()
    {
        InitializeComponent();
        BuildUi();
        Shown += async (_, _) => await RefreshStartupStatusAsync();
    }

    private void BuildUi()
    {
        Text = "Gemini CLI Code";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(980, 680);
        Size = new Size(1180, 780);

        var menuStrip = new MenuStrip { Dock = DockStyle.Top };
        var actionsMenu = new ToolStripMenuItem("Actions");
        var repositoryMenu = new ToolStripMenuItem("Config");
        _authMenuItem = new ToolStripMenuItem("Switch Gemini User", null, (_, _) => OpenAuth());
        _quotaMenuItem = new ToolStripMenuItem("Check Quota", null, async (_, _) => await ShowQuotaAsync());
        _manageJiraStoryMenuItem = new ToolStripMenuItem("Manage Jira Story", null, async (_, _) => await OpenJiraStoryManagerAsync());
        _selectSalesforceOrgMenuItem = new ToolStripMenuItem("Select Salesforce Org", null, async (_, _) => await SelectSalesforceOrgAsync());
        _reviewGitRepoMenuItem = new ToolStripMenuItem("Review Git Repo", null, async (_, _) => await OpenGitReviewAsync());
        _deployGitChangesMenuItem = new ToolStripMenuItem("Deploy Git Changes", null, async (_, _) => await DeployGitChangesAsync());
        _stopMenuItem = new ToolStripMenuItem("Stop", null, (_, _) => _cancellation?.Cancel()) { Enabled = false };
        actionsMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _authMenuItem,
            _quotaMenuItem,
            _manageJiraStoryMenuItem,
            new ToolStripSeparator(),
            _stopMenuItem
        });
        repositoryMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _selectSalesforceOrgMenuItem,
            _reviewGitRepoMenuItem,
            _deployGitChangesMenuItem
        });
        menuStrip.Items.Add(actionsMenu);
        menuStrip.Items.Add(repositoryMenu);
        MainMenuStrip = menuStrip;

        var mainLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 156));
        Controls.Add(mainLayout);
        mainLayout.Controls.Add(menuStrip, 0, 0);

        var top = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14), BackColor = Color.White };
        mainLayout.Controls.Add(top, 0, 1);

        top.Controls.Add(MakeLabel("Repository", 14, 17, 76));
        _repoPathTextBox = MakeTextBox(Settings.Get("GEMINI_DEFAULT_REPO", @"C:\TRG Development\phoenix"), 96, 12, 430);
        top.Controls.Add(_repoPathTextBox);

        _browseButton = MakeButton("Browse", 536, 11, 82);
        _browseButton.Click += BrowseButton_Click;
        top.Controls.Add(_browseButton);

        top.Controls.Add(MakeLabel("Approval", 14, 49, 76));
        _approvalModeComboBox = new ComboBox
        {
            Location = new Point(96, 44),
            Size = new Size(120, 26),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _approvalModeComboBox.Items.AddRange(new object[] { "auto_edit", "default", "plan", "yolo" });
        _approvalModeComboBox.SelectedIndex = 0;
        top.Controls.Add(_approvalModeComboBox);

        top.Controls.Add(MakeLabel("Model", 236, 49, 50));
        _modelComboBox = new ComboBox
        {
            Location = new Point(292, 44),
            Size = new Size(206, 26),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _modelComboBox.Items.AddRange(new object[]
        {
            "Auto",
            "gemini-2.5-flash",
            "gemini-2.5-pro",
            "gemini-3-flash-preview",
            "gemini-3.1-flash-lite",
            "gemini-3.1-pro-preview"
        });
        _modelComboBox.SelectedIndex = 0;
        top.Controls.Add(_modelComboBox);

        _quotaBadgeLabel = new Label
        {
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(496, 84),
            Size = new Size(112, 96),
            Text = "Quota Left\n--",
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(23, 98, 67),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            BorderStyle = BorderStyle.FixedSingle
        };
        top.Controls.Add(_quotaBadgeLabel);

        _geminiStatusPanel = new Panel
        {
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(50, 84),
            Size = new Size(438, 96),
            BackColor = Color.FromArgb(210, 244, 220),
            BorderStyle = BorderStyle.FixedSingle
        };
        top.Controls.Add(_geminiStatusPanel);

        top.Resize += (_, _) => PositionHeaderStatus(top);

        _geminiUserLabel = MakeStatusField("User", "--", 12, 7, 250);
        _geminiStatusPanel.Controls.Add(_geminiUserLabel);

        _geminiPlanLabel = MakeStatusField("Plan", "--", 12, 33, 250);
        _geminiStatusPanel.Controls.Add(_geminiPlanLabel);

        _geminiActiveModelLabel = MakeStatusField("Running", "--", 12, 59, 250);
        _geminiStatusPanel.Controls.Add(_geminiActiveModelLabel);

        _geminiVersionLabel = MakeStatusField("CLI", "--", 274, 7, 200);
        _geminiStatusPanel.Controls.Add(_geminiVersionLabel);

        _geminiLastUpdatedLabel = MakeStatusField("Last updated", "--", 274, 33, 200);
        _geminiStatusPanel.Controls.Add(_geminiLastUpdatedLabel);

        _salesforceOrgLabel = MakeStatusField("Salesforce Org", "--", 274, 59, 200);
        _geminiStatusPanel.Controls.Add(_salesforceOrgLabel);

        _statusLabel = new Label
        {
            Location = new Point(720, 130),
            Size = new Size(320, 28),
            TextAlign = ContentAlignment.MiddleCenter,
            Text = string.Empty,
            ForeColor = Color.FromArgb(60, 70, 82),
            Font = new Font("Segoe UI", 10, FontStyle.Regular),
            Visible = false
        };

        _processingImage = new PictureBox
        {
            Location = new Point(844, 54),
            Size = new Size(152, 152),
            SizeMode = PictureBoxSizeMode.Zoom,
            Visible = false
        };
        LoadProcessingImage();
        top.Controls.Add(_processingImage);
        top.Controls.Add(_statusLabel);
        PositionHeaderStatus(top);

        var promptPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            BackColor = Color.FromArgb(166, 168, 172)
        };
        mainLayout.Controls.Add(promptPanel, 0, 3);

        _promptTextBox = new TextBox
        {
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            Location = new Point(14, 14),
            Size = new Size(promptPanel.Width - 28, promptPanel.Height - 62),
            Multiline = true,
            AcceptsReturn = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            BorderStyle = BorderStyle.None,
            PlaceholderText = "Type your message here...",
            Font = new Font("Segoe UI", 10),
            BackColor = Color.FromArgb(166, 168, 172),
            ForeColor = Color.FromArgb(22, 28, 35)
        };
        _promptTextBox.KeyDown += async (_, args) =>
        {
            if (args.Control && args.KeyCode == Keys.Enter)
            {
                args.SuppressKeyPress = true;
                await SendAsync();
            }
        };
        promptPanel.Controls.Add(_promptTextBox);

        _sendButton = new Button
        {
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            Location = new Point(14, promptPanel.Height - 42),
            Size = new Size(promptPanel.Width - 28, 30),
            Text = "Send [please authenticate first]",
            Enabled = false,
            BackColor = Color.FromArgb(23, 98, 67),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        _sendButton.FlatAppearance.BorderSize = 0;
        _sendButton.Click += async (_, _) => await SendAsync();
        promptPanel.Controls.Add(_sendButton);

        _outputTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = true,
            Font = new Font("Consolas", 9),
            BackColor = Color.FromArgb(16, 22, 30),
            ForeColor = Color.FromArgb(225, 235, 245)
        };
        mainLayout.Controls.Add(_outputTextBox, 0, 2);

        CreateSalesforceOrgSelectionPanel();
        Controls.Add(_salesforceOrgSelectionPanel);
        _salesforceOrgSelectionPanel.BringToFront();
        CreateGitReviewPanel();
        Controls.Add(_gitReviewPanel);
        _gitReviewPanel.BringToFront();
        CreateJiraStoryPanel();
        Controls.Add(_jiraStoryPanel);
        _jiraStoryPanel.BringToFront();
        CreateJiraStoryPreviewPanel();
        Controls.Add(_jiraStoryPreviewPanel);
        _jiraStoryPreviewPanel.BringToFront();
        CreateGeminiAnalysisPanel();
        Controls.Add(_geminiAnalysisPanel);
        _geminiAnalysisPanel.BringToFront();
        PositionSalesforceOrgSelectionPanel();
        PositionGitReviewPanel();
        PositionJiraStoryPanel();
        PositionJiraStoryPreviewPanel();
        PositionGeminiAnalysisPanel();
        Resize += (_, _) =>
        {
            PositionSalesforceOrgSelectionPanel();
            PositionGitReviewPanel();
            PositionJiraStoryPanel();
            PositionJiraStoryPreviewPanel();
            PositionGeminiAnalysisPanel();
        };
    }

    private void PositionHeaderStatus(Control top)
    {
        const int statusTop = 72;
        const int gap = 8;
        const int quotaWidth = 112;
        var targetRight = Math.Max(_browseButton.Right, _repoPathTextBox.Right);
        var totalWidth = Math.Max(520, targetRight - 14);
        var statusWidth = Math.Max(360, totalWidth - quotaWidth - gap);

        _geminiStatusPanel.Size = new Size(statusWidth, _geminiStatusPanel.Height);
        _geminiStatusPanel.Location = new Point(14, statusTop);
        _quotaBadgeLabel.Size = new Size(quotaWidth, _quotaBadgeLabel.Height);
        _quotaBadgeLabel.Location = new Point(_geminiStatusPanel.Right + gap, statusTop);

        var rightStart = _quotaBadgeLabel.Right + 14;
        var rightWidth = Math.Max(240, top.ClientSize.Width - rightStart - 14);
        var centerX = rightStart + rightWidth / 2;
        _processingImage.Location = new Point(centerX - _processingImage.Width / 2, -2);
        _statusLabel.Location = new Point(centerX - _statusLabel.Width / 2, _processingImage.Bottom - 4);
    }

    private void CreateSalesforceOrgSelectionPanel()
    {
        _salesforceOrgSelectionPanel = new Panel
        {
            Size = new Size(620, 340),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Visible = false
        };

        var titleLabel = new Label
        {
            Text = "Select Salesforce Org",
            Location = new Point(14, 12),
            Size = new Size(300, 24),
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            ForeColor = Color.FromArgb(22, 28, 35)
        };

        _salesforceOrgListBox = new ListBox
        {
            Location = new Point(14, 44),
            Size = new Size(590, 238),
            Font = new Font("Consolas", 10),
            IntegralHeight = false
        };
        _salesforceOrgListBox.DoubleClick += (_, _) => SelectHighlightedSalesforceOrg();

        _salesforceOrgSelectButton = new Button
        {
            Text = "Select",
            Location = new Point(404, 296),
            Size = new Size(96, 30)
        };
        _salesforceOrgSelectButton.Click += (_, _) => SelectHighlightedSalesforceOrg();

        _salesforceOrgCancelButton = new Button
        {
            Text = "Cancel",
            Location = new Point(508, 296),
            Size = new Size(96, 30)
        };
        _salesforceOrgCancelButton.Click += (_, _) => HideSalesforceOrgSelectionPanel();

        _salesforceOrgSelectionPanel.Controls.Add(titleLabel);
        _salesforceOrgSelectionPanel.Controls.Add(_salesforceOrgListBox);
        _salesforceOrgSelectionPanel.Controls.Add(_salesforceOrgSelectButton);
        _salesforceOrgSelectionPanel.Controls.Add(_salesforceOrgCancelButton);
    }

    private void CreateGitReviewPanel()
    {
        _gitReviewPanel = new Panel
        {
            Size = new Size(1040, 560),
            BackColor = Color.FromArgb(245, 246, 248),
            BorderStyle = BorderStyle.FixedSingle,
            Visible = false
        };

        var titleLabel = new Label
        {
            Text = "Review Git Repo",
            Location = new Point(14, 12),
            Size = new Size(240, 24),
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            ForeColor = Color.FromArgb(22, 28, 35)
        };

        _gitReviewBranchLabel = new Label
        {
            Location = new Point(480, 14),
            Size = new Size(320, 22),
            Text = "Branch: loading...",
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = Color.FromArgb(15, 23, 42),
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            AutoEllipsis = true
        };

        _gitReviewRefreshButton = new Button
        {
            Text = "Refresh",
            Location = new Point(814, 10),
            Size = new Size(96, 30)
        };
        _gitReviewRefreshButton.Click += async (_, _) => await RefreshGitReviewAsync();

        _gitReviewCloseButton = new Button
        {
            Text = "Close",
            Location = new Point(918, 10),
            Size = new Size(96, 30)
        };
        _gitReviewCloseButton.Click += (_, _) => HideGitReviewPanel();

        _gitReviewStatusLabel = new Label
        {
            Location = new Point(14, 44),
            Size = new Size(1000, 22),
            Text = "Ready",
            ForeColor = Color.FromArgb(55, 65, 81),
            AutoEllipsis = true
        };

        _gitChangedFilesListBox = new ListBox
        {
            Location = new Point(14, 76),
            Size = new Size(310, 462),
            Font = new Font("Consolas", 9),
            IntegralHeight = false
        };
        _gitChangedFilesListBox.SelectedIndexChanged += async (_, _) => await LoadSelectedGitDiffAsync();

        _gitDiffViewer = new RichTextBox
        {
            Location = new Point(334, 76),
            Size = new Size(680, 462),
            BackColor = Color.White,
            ForeColor = Color.FromArgb(30, 30, 30),
            Font = new Font("Consolas", 9),
            ReadOnly = true,
            WordWrap = false,
            BorderStyle = BorderStyle.FixedSingle
        };

        _gitReviewPanel.Controls.Add(titleLabel);
        _gitReviewPanel.Controls.Add(_gitReviewBranchLabel);
        _gitReviewPanel.Controls.Add(_gitReviewRefreshButton);
        _gitReviewPanel.Controls.Add(_gitReviewCloseButton);
        _gitReviewPanel.Controls.Add(_gitReviewStatusLabel);
        _gitReviewPanel.Controls.Add(_gitChangedFilesListBox);
        _gitReviewPanel.Controls.Add(_gitDiffViewer);
    }

    private void CreateJiraStoryPanel()
    {
        _jiraStoryPanel = new Panel
        {
            Size = new Size(1080, 590),
            BackColor = Color.FromArgb(245, 246, 248),
            BorderStyle = BorderStyle.FixedSingle,
            Visible = false
        };

        var titleLabel = new Label
        {
            Text = "Manage Jira Story",
            Location = new Point(14, 12),
            Size = new Size(220, 24),
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            ForeColor = Color.FromArgb(22, 28, 35)
        };

        _jiraLoadButton = new Button
        {
            Text = "Load",
            Location = new Point(748, 10),
            Size = new Size(86, 30)
        };
        _jiraLoadButton.Click += async (_, _) => await LoadJiraStoriesAsync();

        _jiraCloseButton = new Button
        {
            Text = "Close",
            Location = new Point(936, 10),
            Size = new Size(86, 30)
        };
        _jiraCloseButton.Click += (_, _) => HideJiraStoryPanel();

        _jiraSearchTextBox = MakeOverlayTextBox("Search work", 14, 48, 170);
        _jiraProjectTextBox = MakeOverlayTextBox(Settings.Get("JIRA_PROJECT_KEY", "PNX"), 194, 48, 90);
        _jiraTypeComboBox = MakeOverlayComboBox(294, 48, 90, "Story", "Task", "Bug");
        _jiraStatusComboBox = MakeOverlayComboBox(394, 48, 130, string.Empty, "To Do", "In Development", "Done");
        _jiraLeadConsultantComboBox = MakeOverlayComboBox(534, 48, 145, "Current User");
        _jiraSprintTextBox = MakeOverlayTextBox("Phoenix_94.0_Sprint 1", 689, 48, 190);

        _jiraStatusLabel = new Label
        {
            Location = new Point(14, 82),
            Size = new Size(1000, 22),
            Text = "Jira stories: not loaded",
            ForeColor = Color.FromArgb(55, 65, 81),
            AutoEllipsis = true
        };

        _jiraStoriesGrid = new DataGridView
        {
            Location = new Point(14, 112),
            Size = new Size(1048, 456),
            AutoGenerateColumns = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            MultiSelect = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            DataSource = _jiraStories,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            ScrollBars = ScrollBars.Both,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            EnableHeadersVisualStyles = false,
            RowTemplate = { Height = 24, Resizable = DataGridViewTriState.False }
        };
        _jiraStoriesGrid.DefaultCellStyle.BackColor = Color.White;
        _jiraStoriesGrid.DefaultCellStyle.ForeColor = Color.Black;
        _jiraStoriesGrid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0, 120, 215);
        _jiraStoriesGrid.DefaultCellStyle.SelectionForeColor = Color.White;
        _jiraStoriesGrid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(245, 245, 245);
        _jiraStoriesGrid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(245, 245, 245);
        _jiraStoriesGrid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Black;
        _jiraStorySelectionMenu = new ContextMenuStrip();
        _jiraStorySelectionMenu.Items.Add("Process", null, async (_, _) => await ProcessSelectedJiraStoryAsync());
        _jiraStorySelectionMenu.Items.Add("Analyze", null, async (_, _) => await AnalyzeSelectedJiraStoryAsync());
        _jiraStorySelectionMenu.Items.Add("Show Story Content", null, async (_, _) => await ShowSelectedJiraStoryContentAsync());
        _jiraStoriesGrid.CellMouseDown += JiraStoriesGrid_CellMouseDown;

        AddJiraGridColumn("Key", nameof(JiraWorkItem.Key), 95);
        AddJiraGridColumn("Summary", nameof(JiraWorkItem.Summary), 420);
        AddJiraGridColumn("Sprint", nameof(JiraWorkItem.Sprint), 160);
        AddJiraGridColumn("Status", nameof(JiraWorkItem.Status), 130);
        AddJiraGridColumn("Fix Versions", nameof(JiraWorkItem.FixVersions), 120);
        AddJiraGridColumn("Story Points", nameof(JiraWorkItem.StoryPoints), 90);
        AddJiraGridColumn("Assignee", nameof(JiraWorkItem.Assignee), 140);

        _jiraStoryPanel.Controls.Add(titleLabel);
        _jiraStoryPanel.Controls.Add(_jiraLoadButton);
        _jiraStoryPanel.Controls.Add(_jiraCloseButton);
        _jiraStoryPanel.Controls.Add(_jiraSearchTextBox);
        _jiraStoryPanel.Controls.Add(_jiraProjectTextBox);
        _jiraStoryPanel.Controls.Add(_jiraTypeComboBox);
        _jiraStoryPanel.Controls.Add(_jiraStatusComboBox);
        _jiraStoryPanel.Controls.Add(_jiraLeadConsultantComboBox);
        _jiraStoryPanel.Controls.Add(_jiraSprintTextBox);
        _jiraStoryPanel.Controls.Add(_jiraStatusLabel);
        _jiraStoryPanel.Controls.Add(_jiraStoriesGrid);
    }

    private void CreateJiraStoryPreviewPanel()
    {
        _jiraStoryPreviewPanel = new Panel
        {
            Size = new Size(980, 560),
            BackColor = Color.FromArgb(245, 246, 248),
            BorderStyle = BorderStyle.FixedSingle,
            Visible = false
        };

        _jiraStoryPreviewTitleLabel = new Label
        {
            Text = "Jira Story Preview",
            Location = new Point(14, 12),
            Size = new Size(760, 24),
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            ForeColor = Color.FromArgb(22, 28, 35),
            AutoEllipsis = true
        };

        _jiraStoryPreviewCloseButton = new Button
        {
            Text = "Close",
            Location = new Point(866, 10),
            Size = new Size(96, 30)
        };
        _jiraStoryPreviewCloseButton.Click += (_, _) => HideJiraStoryPreviewPanel();

        _jiraStoryPreviewBrowser = new WebBrowser
        {
            Location = new Point(14, 48),
            Size = new Size(948, 494),
            AllowWebBrowserDrop = false,
            ScriptErrorsSuppressed = true
        };

        _jiraStoryPreviewPanel.Controls.Add(_jiraStoryPreviewTitleLabel);
        _jiraStoryPreviewPanel.Controls.Add(_jiraStoryPreviewCloseButton);
        _jiraStoryPreviewPanel.Controls.Add(_jiraStoryPreviewBrowser);
    }

    private void CreateGeminiAnalysisPanel()
    {
        _geminiAnalysisPanel = new Panel
        {
            Size = new Size(980, 560),
            BackColor = Color.FromArgb(245, 246, 248),
            BorderStyle = BorderStyle.FixedSingle,
            Visible = false
        };

        _geminiAnalysisTitleLabel = new Label
        {
            Text = "Gemini Story Analysis",
            Location = new Point(14, 12),
            Size = new Size(760, 24),
            Font = new Font("Segoe UI", 10, FontStyle.Bold),
            ForeColor = Color.FromArgb(22, 28, 35),
            AutoEllipsis = true
        };

        _geminiAnalysisCloseButton = new Button
        {
            Text = "Close",
            Location = new Point(866, 10),
            Size = new Size(96, 30)
        };
        _geminiAnalysisCloseButton.Click += (_, _) => HideGeminiAnalysisPanel();

        _geminiAnalysisBrowser = new WebBrowser
        {
            Location = new Point(14, 48),
            Size = new Size(948, 494),
            AllowWebBrowserDrop = false,
            ScriptErrorsSuppressed = true
        };

        _geminiAnalysisPanel.Controls.Add(_geminiAnalysisTitleLabel);
        _geminiAnalysisPanel.Controls.Add(_geminiAnalysisCloseButton);
        _geminiAnalysisPanel.Controls.Add(_geminiAnalysisBrowser);
    }

    private void AddJiraGridColumn(string header, string propertyName, int width)
    {
        _jiraStoriesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            DataPropertyName = propertyName,
            Width = width
        });
    }

    private void PositionSalesforceOrgSelectionPanel()
    {
        if (_salesforceOrgSelectionPanel is null)
        {
            return;
        }

        _salesforceOrgSelectionPanel.Location = new Point(
            Math.Max(12, (ClientSize.Width - _salesforceOrgSelectionPanel.Width) / 2),
            Math.Max(40, (ClientSize.Height - _salesforceOrgSelectionPanel.Height) / 2));
    }

    private void PositionGitReviewPanel()
    {
        if (_gitReviewPanel is null)
        {
            return;
        }

        var width = Math.Min(1040, Math.Max(720, ClientSize.Width - 48));
        var height = Math.Min(560, Math.Max(420, ClientSize.Height - 92));
        _gitReviewPanel.Size = new Size(width, height);
        _gitReviewPanel.Location = new Point(
            Math.Max(12, (ClientSize.Width - _gitReviewPanel.Width) / 2),
            Math.Max(40, (ClientSize.Height - _gitReviewPanel.Height) / 2));

        _gitReviewBranchLabel.Location = new Point(Math.Max(260, width - 560), 14);
        _gitReviewBranchLabel.Size = new Size(320, 22);
        _gitReviewRefreshButton.Location = new Point(width - 226, 10);
        _gitReviewCloseButton.Location = new Point(width - 122, 10);
        _gitReviewStatusLabel.Size = new Size(width - 28, 22);
        _gitChangedFilesListBox.Size = new Size(310, height - 98);
        _gitDiffViewer.Location = new Point(334, 76);
        _gitDiffViewer.Size = new Size(width - 358, height - 98);
    }

    private void PositionJiraStoryPanel()
    {
        if (_jiraStoryPanel is null)
        {
            return;
        }

        var width = Math.Min(1080, Math.Max(820, ClientSize.Width - 48));
        var height = Math.Min(590, Math.Max(460, ClientSize.Height - 92));
        _jiraStoryPanel.Size = new Size(width, height);
        _jiraStoryPanel.Location = new Point(
            Math.Max(12, (ClientSize.Width - _jiraStoryPanel.Width) / 2),
            Math.Max(40, (ClientSize.Height - _jiraStoryPanel.Height) / 2));

        _jiraLoadButton.Location = new Point(width - 216, 10);
        _jiraCloseButton.Location = new Point(width - 122, 10);
        _jiraStatusLabel.Size = new Size(width - 28, 22);
        _jiraStoriesGrid.Size = new Size(width - 28, height - 134);
    }

    private void PositionJiraStoryPreviewPanel()
    {
        if (_jiraStoryPreviewPanel is null)
        {
            return;
        }

        var width = Math.Min(980, Math.Max(720, ClientSize.Width - 72));
        var height = Math.Min(560, Math.Max(420, ClientSize.Height - 112));
        _jiraStoryPreviewPanel.Size = new Size(width, height);
        _jiraStoryPreviewPanel.Location = new Point(
            Math.Max(12, (ClientSize.Width - _jiraStoryPreviewPanel.Width) / 2),
            Math.Max(48, (ClientSize.Height - _jiraStoryPreviewPanel.Height) / 2));

        _jiraStoryPreviewCloseButton.Location = new Point(width - 114, 10);
        _jiraStoryPreviewTitleLabel.Size = new Size(width - 150, 24);
        _jiraStoryPreviewBrowser.Size = new Size(width - 28, height - 66);
    }

    private void PositionGeminiAnalysisPanel()
    {
        if (_geminiAnalysisPanel is null)
        {
            return;
        }

        var width = Math.Min(980, Math.Max(720, ClientSize.Width - 72));
        var height = Math.Min(560, Math.Max(420, ClientSize.Height - 112));
        _geminiAnalysisPanel.Size = new Size(width, height);
        _geminiAnalysisPanel.Location = new Point(
            Math.Max(12, (ClientSize.Width - _geminiAnalysisPanel.Width) / 2),
            Math.Max(48, (ClientSize.Height - _geminiAnalysisPanel.Height) / 2));

        _geminiAnalysisCloseButton.Location = new Point(width - 114, 10);
        _geminiAnalysisTitleLabel.Size = new Size(width - 150, 24);
        _geminiAnalysisBrowser.Size = new Size(width - 28, height - 66);
    }

    private async Task SendAsync()
    {
        if (!_isGeminiAuthenticated)
        {
            MessageBox.Show(
                this,
                "Please authenticate Gemini first, then run Check Quota to confirm the account.",
                "Authentication Required",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        try
        {
            SetBusy(true, "Running Gemini CLI...");
            _cancellation = new CancellationTokenSource();
            var exitCode = await _runner.SendAsync(
                _repoPathTextBox.Text.Trim(),
                _promptTextBox.Text.Trim(),
                GetSelectedGeminiModel(),
                _approvalModeComboBox.Text,
                Log,
                _cancellation.Token);

            _statusLabel.Text = exitCode == 0
                ? "Gemini CLI finished."
                : $"Gemini CLI finished with exit code {exitCode}.";
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Cancelled.";
        }
        catch (Exception ex)
        {
            Log("Error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Gemini CLI Chat Tester", MessageBoxButtons.OK, MessageBoxIcon.Error);
            _statusLabel.Text = "Error.";
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
        }
    }

    private void OpenAuth()
    {
        try
        {
            _runner.OpenAuthentication(_repoPathTextBox.Text.Trim(), Log);
            Log("Opened Gemini CLI authentication. Complete the browser sign-in, then run Check Quota to enable Send.");
            _statusLabel.Text = "Gemini authentication opened.";
        }
        catch (Exception ex)
        {
            Log("Auth error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Gemini CLI Chat Tester", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task ShowQuotaAsync()
    {
        try
        {
            SetBusy(true, "Checking Gemini quota...");
            _cancellation = new CancellationTokenSource();
            var quota = await _runner.GetQuotaSummaryAsync(
                _repoPathTextBox.Text.Trim(),
                GetSelectedGeminiModel(),
                _cancellation.Token);
            UpdateGeminiStatus(quota);
            SetGeminiAuthenticated(IsAuthenticatedQuota(quota));
            _statusLabel.Text = "Quota check finished.";
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Quota check cancelled.";
        }
        catch (Exception ex)
        {
            Log("Quota error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Gemini CLI Chat Tester", MessageBoxButtons.OK, MessageBoxIcon.Error);
            _statusLabel.Text = "Quota check error.";
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
        }
    }

    private async Task RefreshStartupStatusAsync()
    {
        try
        {
            SetBusy(true, "Checking Gemini quota...");
            _cancellation = new CancellationTokenSource();

            var quota = await _runner.GetQuotaSummaryAsync(
                _repoPathTextBox.Text.Trim(),
                GetSelectedGeminiModel(),
                _cancellation.Token);
            UpdateGeminiStatus(quota);
            SetGeminiAuthenticated(IsAuthenticatedQuota(quota));
            _statusLabel.Text = "Quota check finished.";
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Quota check cancelled.";
        }
        catch (Exception ex)
        {
            Log("Startup quota error: " + ex.Message);
            _statusLabel.Text = "Quota check error.";
            SetGeminiAuthenticated(false);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
        }
    }

    private async Task SelectSalesforceOrgAsync()
    {
        try
        {
            SetBusy(true, "Loading Salesforce orgs...");
            var orgs = await _salesforceCliService.GetOrgListAsync();
            if (orgs.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "No Salesforce orgs found. Please login with Salesforce CLI first.",
                    "No Orgs Found",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            ShowSalesforceOrgSelectionPanel(orgs);
        }
        catch (Exception ex)
        {
            Log("Salesforce org load error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Salesforce Org Selection", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
            if (_salesforceOrgSelectionPanel.Visible)
            {
                SetMainControlsEnabled(false);
            }
        }
    }

    private async Task DeployGitChangesAsync()
    {
        var repoPath = _repoPathTextBox.Text.Trim();
        var selectedOrg = _selectedSalesforceOrgAlias?.Trim();

        if (string.IsNullOrWhiteSpace(selectedOrg))
        {
            MessageBox.Show(
                this,
                "Please select a Salesforce org from Config > Select Salesforce Org before deploying.",
                "Salesforce Org Required",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        try
        {
            SetBusy(true, "Checking Git changes...");
            var changedFiles = await _gitService.GetChangedFilesAsync(repoPath);
            if (changedFiles.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "No Git changes were found in the selected repository. Nothing to deploy.",
                    "No Git Changes",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            var deployableFiles = changedFiles
                .Where(file => File.Exists(Path.Combine(repoPath, file.Path)))
                .ToList();

            if (deployableFiles.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "Git changes were found, but none of them are deployable existing files. Deleted/missing files are not deployed by this action.",
                    "No Deployable Changes",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            var skippedCount = changedFiles.Count - deployableFiles.Count;
            var confirmationMessage = $"Deploy {deployableFiles.Count} changed file(s) to Salesforce org '{selectedOrg}'?";
            if (skippedCount > 0)
            {
                confirmationMessage += $"{Environment.NewLine}{Environment.NewLine}{skippedCount} deleted/missing file(s) will be skipped.";
            }

            var confirmation = MessageBox.Show(
                this,
                confirmationMessage,
                "Deploy Git Changes",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (confirmation != DialogResult.Yes)
            {
                return;
            }

            _cancellation = new CancellationTokenSource();
            SetBusy(true, $"Deploying {deployableFiles.Count} Git change(s) to {selectedOrg}...");
            Log($"Starting Salesforce deploy to {selectedOrg}. Changed files: {deployableFiles.Count}.");

            var result = await _salesforceCliService.DeployChangedFilesAsync(
                repoPath,
                selectedOrg,
                deployableFiles,
                Log,
                _cancellation.Token);

            if (result.ExitCode == 0)
            {
                Log("Salesforce deploy completed successfully.");
                MessageBox.Show(
                    this,
                    "Salesforce deploy completed successfully.",
                    "Deploy Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            else
            {
                var message = string.IsNullOrWhiteSpace(result.StandardError)
                    ? result.StandardOutput
                    : result.StandardError;
                Log($"Salesforce deploy failed with exit code {result.ExitCode}.");
                MessageBox.Show(
                    this,
                    string.IsNullOrWhiteSpace(message) ? $"Salesforce deploy failed with exit code {result.ExitCode}." : message,
                    "Deploy Failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
        catch (OperationCanceledException)
        {
            Log("Salesforce deploy cancelled.");
            MessageBox.Show(this, "Salesforce deploy was cancelled.", "Deploy Cancelled", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("Salesforce deploy error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Deploy Git Changes", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
        }
    }

    private async Task OpenJiraStoryManagerAsync()
    {
        ShowJiraStoryPanel();
        if (_jiraStories.Count == 0)
        {
            await LoadJiraStoriesAsync();
        }
    }

    private void ShowJiraStoryPanel()
    {
        PositionJiraStoryPanel();
        SetMainControlsEnabled(false);
        _jiraStoryPanel.Visible = true;
        _jiraStoryPanel.BringToFront();
        _jiraStoriesGrid.Focus();
    }

    private void HideJiraStoryPanel()
    {
        _jiraStoryPanel.Visible = false;
        SetMainControlsEnabled(true);
        _promptTextBox.Focus();
    }

    private async Task LoadJiraStoriesAsync()
    {
        await RunJiraStoryActionAsync("Jira stories: loading...", async () =>
        {
            var stories = await _jiraService.SearchStoriesAsync(BuildJiraStoryFilter());
            _jiraStories.Clear();
            foreach (var story in stories)
            {
                _jiraStories.Add(story);
            }

            _jiraStatusLabel.Text = $"Jira stories: {stories.Count} loaded";
            Log($"Loaded {stories.Count} Jira stories.");
        });
    }

    private async Task RunJiraStoryActionAsync(string status, Func<Task> action)
    {
        _jiraStatusLabel.Text = status;
        _jiraLoadButton.Enabled = false;
        _jiraStoriesGrid.Enabled = false;
        Cursor = Cursors.WaitCursor;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _jiraStatusLabel.Text = "Jira stories: load failed";
            Log("Jira error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Manage Jira Story", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Cursor = Cursors.Default;
            _jiraLoadButton.Enabled = true;
            _jiraStoriesGrid.Enabled = true;
        }
    }

    private JiraStoryFilter BuildJiraStoryFilter()
    {
        return new JiraStoryFilter
        {
            SearchText = _jiraSearchTextBox.Text.Trim().Equals("Search work", StringComparison.OrdinalIgnoreCase) ? string.Empty : _jiraSearchTextBox.Text.Trim(),
            SpaceOrProject = _jiraProjectTextBox.Text.Trim(),
            IssueType = _jiraTypeComboBox.Text.Trim(),
            Status = _jiraStatusComboBox.Text.Trim(),
            LeadConsultant = _jiraLeadConsultantComboBox.Text.Trim(),
            Sprint = _jiraSprintTextBox.Text.Trim()
        };
    }

    private async Task ProcessSelectedJiraStoryAsync()
    {
        if (GetSelectedJiraStory() is not { } story)
        {
            MessageBox.Show(this, "Please select one Jira story first.", "Manage Jira Story", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var package = CreateJiraStoryPackage(story);
        if (!File.Exists(package.AnalysisPath))
        {
            MessageBox.Show(
                this,
                $"No cached Gemini analysis was found for {story.Key}. Please run Analyze first.",
                "Analysis Required",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        if (!_isGeminiAuthenticated)
        {
            MessageBox.Show(
                this,
                "Please authenticate Gemini first, then run Check Quota before processing a Jira story.",
                "Authentication Required",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        try
        {
            _jiraStorySelectionMenu.Close();
            _jiraStoryPanel.Visible = false;
            _jiraStoryPreviewPanel.Visible = false;
            SetBusy(true, $"Processing {story.Key} with Gemini...");
            _cancellation = new CancellationTokenSource();

            Log($"Jira process started: {story.Key} - {story.Summary}");
            Log($"Step 1/3: Using cached Gemini analysis: {package.AnalysisPath}");
            var repoPath = _repoPathTextBox.Text.Trim();
            var changedFilesBefore = await _gitService.GetChangedFilesAsync(repoPath);
            var prompt = BuildJiraStoryProcessPrompt(story, package);
            var processOutput = new System.Text.StringBuilder();

            Log($"Step 2/3: Launching Gemini CLI to implement safe Salesforce repo changes from @{package.RelativeAnalysisPath}...");
            var exitCode = await _runner.SendAsync(
                repoPath,
                prompt,
                GetSelectedGeminiModel(),
                _approvalModeComboBox.Text,
                line =>
                {
                    processOutput.AppendLine(line);
                    Log("Gemini CLI: " + line);
                },
                _cancellation.Token);

            var changedFilesAfter = await _gitService.GetChangedFilesAsync(repoPath);
            var newChangeCount = CountNewGitChanges(changedFilesBefore, changedFilesAfter);
            if (exitCode == 0)
            {
                Log($"Step 3/3: Gemini processing finished. New changed files: {newChangeCount}; total changed files: {changedFilesAfter.Count}.");
            }
            else
            {
                UpdateQuotaBadgeFromGeminiError(processOutput.ToString());
                Log($"Step 3/3: Gemini processing failed with exit code {exitCode}. Existing changed files: {changedFilesAfter.Count}; new changed files: {newChangeCount}.");
            }
            SetBusy(false);

            if (exitCode != 0)
            {
                MessageBox.Show(
                    this,
                    $"Gemini CLI finished with exit code {exitCode}. Git Review will open so you can inspect any partial changes.",
                    "Process Jira Story",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            else if (changedFilesAfter.Count == changedFilesBefore.Count)
            {
                MessageBox.Show(
                    this,
                    "Gemini CLI finished, but no new git changes were detected. The cached analysis may not contain clear implementable items, or Gemini may have decided the work was ambiguous.",
                    "No Changes Detected",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            else
            {
                Log($"Gemini produced {newChangeCount} new changed file(s).");
            }

            await OpenGitReviewAsync();
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Jira processing cancelled.";
        }
        catch (Exception ex)
        {
            Log("Jira process error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Process Jira Story", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
            if (_gitReviewPanel.Visible)
            {
                SetMainControlsEnabled(false);
            }
        }
    }

    private async Task AnalyzeSelectedJiraStoryAsync()
    {
        if (GetSelectedJiraStory() is not { } story)
        {
            MessageBox.Show(this, "Please select one Jira story first.", "Manage Jira Story", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            _jiraStorySelectionMenu.Close();
            _jiraStoryPanel.Visible = false;
            _jiraStoryPreviewPanel.Visible = false;
            SetBusy(true, $"Analyzing {story.Key} with Gemini...");
            _cancellation = new CancellationTokenSource();

            Log($"Jira analysis started: {story.Key} - {story.Summary}");

            var cachedPackage = CreateJiraStoryPackage(story);
            if (File.Exists(cachedPackage.AnalysisPath))
            {
                Log($"Cached Gemini analysis found: {cachedPackage.AnalysisPath}");
                var cachedResponse = await File.ReadAllTextAsync(cachedPackage.AnalysisPath, _cancellation.Token);
                ShowGeminiAnalysisResponse(story, cachedPackage.HtmlPath, 0, cachedResponse, "Loaded from cache");
                return;
            }

            if (!_isGeminiAuthenticated)
            {
                MessageBox.Show(
                    this,
                    "Please authenticate Gemini first, then run Check Quota before analyzing a Jira story.",
                    "Authentication Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            Log("Step 1/4: Fetching Jira story content and inline assets...");
            var package = await SaveJiraStoryPackageAsync(story, _cancellation.Token);
            Log($"Step 2/4: Gemini instruction README created: {package.ReadmePath}");
            var prompt = BuildJiraStoryAnalysisPrompt(story, package);
            var responseBuilder = new System.Text.StringBuilder();

            Log($"Step 3/4: Launching Gemini CLI with README reference @{package.RelativeReadmePath}...");
            var exitCode = await _runner.SendAsync(
                _repoPathTextBox.Text.Trim(),
                prompt,
                GetSelectedGeminiModel(),
                _approvalModeComboBox.Text,
                line =>
                {
                    responseBuilder.AppendLine(line);
                    Log("Gemini CLI: " + line);
                },
                _cancellation.Token);

            Log($"Step 4/4: Gemini CLI finished with exit code {exitCode}.");
            var response = responseBuilder.ToString().Trim();
            await File.WriteAllTextAsync(package.AnalysisPath, response, _cancellation.Token);
            Log($"Saved Gemini analysis cache: {package.AnalysisPath}");
            DeleteJiraStoryPackageWorkingFiles(package);
            ShowGeminiAnalysisResponse(story, package.HtmlPath, exitCode, response);
        }
        catch (OperationCanceledException)
        {
            _statusLabel.Text = "Jira analysis cancelled.";
        }
        catch (Exception ex)
        {
            Log("Jira analysis error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Analyze Jira Story", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
            if (_geminiAnalysisPanel.Visible)
            {
                SetMainControlsEnabled(false);
            }
        }
    }

    private async Task<JiraStoryPackage> SaveJiraStoryPackageAsync(JiraWorkItem story, CancellationToken cancellationToken)
    {
        var package = CreateJiraStoryPackage(story);

        var storyHtml = await _jiraService.GetStoryHtmlAsync(story.Key);
        var assetsRoot = Path.Combine(package.PackageRoot, "assets");
        Directory.CreateDirectory(assetsRoot);

        storyHtml = CopyHtmlImageAssets(storyHtml, assetsRoot);
        await File.WriteAllTextAsync(package.HtmlPath, storyHtml, cancellationToken);
        await File.WriteAllTextAsync(
            package.ReadmePath,
            BuildJiraStoryPackageReadme(story, package.HtmlPath, package.RelativeHtmlPath, assetsRoot),
            cancellationToken);

        Log($"Saved Jira story package: {package.HtmlPath}");
        Log($"Saved Gemini analysis README: {package.ReadmePath}");
        return package;
    }

    private JiraStoryPackage CreateJiraStoryPackage(JiraWorkItem story)
    {
        var repoPath = _repoPathTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(repoPath) || !Directory.Exists(repoPath))
        {
            throw new DirectoryNotFoundException($"Repository folder does not exist: {repoPath}");
        }

        var packageRoot = Path.Combine(repoPath, ".gemini", "jira-stories", MakeSafePathSegment(story.Key));
        var htmlPath = Path.Combine(packageRoot, "story.html");
        var readmePath = Path.Combine(packageRoot, "README_FOR_GEMINI.md");
        var analysisPath = Path.Combine(packageRoot, "gemini-analysis.md");
        var relativeHtmlPath = Path.GetRelativePath(repoPath, htmlPath).Replace('\\', '/');
        var relativeReadmePath = Path.GetRelativePath(repoPath, readmePath).Replace('\\', '/');
        var relativeAnalysisPath = Path.GetRelativePath(repoPath, analysisPath).Replace('\\', '/');
        return new JiraStoryPackage(htmlPath, relativeHtmlPath, readmePath, relativeReadmePath, analysisPath, relativeAnalysisPath, packageRoot, story.Key, story.Summary);
    }

    private void DeleteJiraStoryPackageWorkingFiles(JiraStoryPackage package)
    {
        if (!Directory.Exists(package.PackageRoot))
        {
            return;
        }

        var packageRoot = Path.GetFullPath(package.PackageRoot);
        var analysisPath = Path.GetFullPath(package.AnalysisPath);

        foreach (var file in Directory.EnumerateFiles(packageRoot, "*", SearchOption.AllDirectories))
        {
            var fullPath = Path.GetFullPath(file);
            if (string.Equals(fullPath, analysisPath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (fullPath.StartsWith(packageRoot, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(fullPath);
            }
        }

        foreach (var directory in Directory.EnumerateDirectories(packageRoot, "*", SearchOption.AllDirectories).OrderByDescending(path => path.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }

        Log("Cleaned Jira story package working files; kept only the cached Gemini analysis.");
    }

    private static string CopyHtmlImageAssets(string html, string assetsRoot)
    {
        return Regex.Replace(
            html,
            "(?i)(<img\\b[^>]*\\bsrc=[\"'])(?<src>file:///[^\"']+)([\"'])",
            match =>
            {
                var sourceUri = WebUtility.HtmlDecode(match.Groups["src"].Value);
                if (!Uri.TryCreate(sourceUri, UriKind.Absolute, out var uri) || !uri.IsFile || !File.Exists(uri.LocalPath))
                {
                    return match.Value;
                }

                var assetName = MakeSafePathSegment(Path.GetFileName(uri.LocalPath));
                var destination = Path.Combine(assetsRoot, assetName);
                File.Copy(uri.LocalPath, destination, overwrite: true);

                var relativeSource = "assets/" + assetName.Replace("\\", "/");
                return match.Groups[1].Value + relativeSource + match.Groups[3].Value;
            });
    }

    private static string BuildJiraStoryPackageReadme(JiraWorkItem story, string htmlPath, string relativeHtmlPath, string assetsRoot)
    {
        return $"""
        # Jira Story Package

        Story: {story.Key}
        Summary: {story.Summary}

        ## Required Task

        This is an execution task, not a readiness check.
        Do not reply that you are ready. Do not wait for more instructions. Return the actual analysis only.

        You already have access to the Phoenix Salesforce repo because Gemini CLI is running from the repo root.

        ## Phoenix Salesforce Layout Guidance

        Always apply this guidance when reading the story and comparing it against the repo:

        - When the Jira story mentions Contact layout, Contact page, Contact UI, or layout for Contact, think of the Flexipage `contact_revolution_page`.
        - When the Jira story mentions Candidate layout, Candidate page, Candidate UI, or layout for Candidate, think of the Flexipage `candidate_revolution_page`.
        - Candidate is a Person Account. Fields that appear as Contact fields generally appear on Candidate/Person Account as `__pc` fields.
        - In this Phoenix Salesforce repo, when a story says "layout", it generally means the Flexipage for that object, not a classic Salesforce page layout, unless the story explicitly says otherwise.
        - Check the Phoenix repo metadata to understand how Flexipages are assigned by profile and record type before deciding what needs to change.
        - If a layout-related requirement is ambiguous, explain whether it likely belongs on `contact_revolution_page`, `candidate_revolution_page`, or both.
        - If the Jira story talks about an add page, create page, or adding a record for an object, and you cannot find a dedicated page/Flexipage for that add experience, check whether the object has quick actions or flows that create/add the record. Identify the relevant quick action and flow metadata before deciding the implementation.
        - If any picklist values are added, edited, removed, hidden, or reordered, check the respective record type picklist value assignments before deciding the implementation.
        - For picklist changes, also check whether the field participates in controlling/dependent picklist behavior, and explain any dependency impact clearly.

        ## Step 1 - Read The Jira Story

        Open and read this local HTML file now:
        @{relativeHtmlPath}

        HTML file: {htmlPath}
        Assets folder: {assetsRoot}

        The story.html file is the source of truth for the Jira story content.
        Image assets copied from Jira are stored in the assets folder and are referenced from story.html with relative paths.
        Treat images as part of the story at their inline position.
        If an image cannot be inspected, list the exact image path under "Ambiguities / Questions".

        ## Step 2 - Compare Against The Salesforce Repo

        Inspect the Salesforce metadata and source files needed to verify what already exists.
        Do not modify files during this analysis.
        Include specific repo paths when you find relevant code or metadata.

        ## Required Output Headings

        - Story Requirements
        - Evidence From Story
        - Salesforce Repo Findings
        - What I Can Implement
        - Ambiguities / Questions
        - Risks / Assumptions
        - Suggested Next Steps

        Use bullet points under each heading. Be specific and practical.
        """;
    }

    private static string BuildJiraStoryAnalysisPrompt(JiraWorkItem story, JiraStoryPackage package)
    {
        return $"""
        Read and follow this Jira analysis instruction file now: @{package.RelativeReadmePath}

        Important:
        - Do not simply acknowledge the instruction file.
        - Open the README, follow every instruction inside it, read the referenced story HTML, and compare it with the Salesforce repo.
        - Return only the completed analysis for {story.Key}: {story.Summary}.
        """;
    }

    private static string BuildJiraStoryProcessPrompt(JiraWorkItem story, JiraStoryPackage package)
    {
        return $"""
        Implement the safe, clearly actionable Salesforce repo changes for Jira story {story.Key}: {story.Summary}.

        Read this cached analysis first:
        @{package.RelativeAnalysisPath}

        Important:
        - You are already running from the Phoenix Salesforce repo root.
        - This is an implementation task. Do not stop after explaining the plan.
        - Use the available file editing tools to create or modify the Salesforce metadata/source files directly.
        - Implement only the changes the analysis says are safe and clear.
        - Do not implement anything listed as ambiguous, blocked, or needing clarification.
        - Do not modify files under `.gemini`.
        - Keep changes focused on the Salesforce repo.
        - If the analysis contains no safe implementable changes, say that clearly and do not invent changes.
        - When layout changes are required, remember that Contact layout usually means Flexipage `contact_revolution_page`, and Candidate layout usually means Flexipage `candidate_revolution_page`.
        - Candidate is a Person Account, so Contact fields generally appear for Candidate as `__pc`.
        - If the story talks about an add page, create page, or adding a record for an object, and there is no obvious dedicated page/Flexipage for that add experience, check whether the object has quick actions or flows that create/add the record. Update the relevant quick action/flow metadata only when the analysis says it is safe and clear.
        - For picklist changes, check record type picklist assignments and controlling/dependent picklist behavior before changing metadata.
        - After making changes, summarize what changed and mention any skipped ambiguous items.

        Go ahead and make the implementation changes now.
        """;
    }

    private static int CountNewGitChanges(IReadOnlyList<GitChangedFile> before, IReadOnlyList<GitChangedFile> after)
    {
        var beforeKeys = before
            .Select(file => $"{file.Status}|{file.Path}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return after.Count(file => !beforeKeys.Contains($"{file.Status}|{file.Path}"));
    }

    private void UpdateQuotaBadgeFromGeminiError(string output)
    {
        var quotaMatch = Regex.Match(
            output,
            @"Quota exhausted for this model\.\s*Reset after\s*([^.]+)\.",
            RegexOptions.IgnoreCase);
        if (!quotaMatch.Success)
        {
            return;
        }

        _quotaBadgeLabel.Text = $"Model\nExhausted\nReset {quotaMatch.Groups[1].Value.Trim()}";
        _quotaBadgeLabel.BackColor = Color.FromArgb(174, 43, 43);
    }

    private void ShowGeminiAnalysisResponse(JiraWorkItem story, string storyHtmlPath, int exitCode, string response, string? statusOverride = null)
    {
        PositionGeminiAnalysisPanel();
        SetMainControlsEnabled(false);
        _geminiAnalysisPanel.Visible = true;
        _geminiAnalysisPanel.BringToFront();
        _geminiAnalysisTitleLabel.Text = $"Gemini Analysis - {story.Key}";

        var safeResponse = ConvertPlainTextToHtml(response);
        var safePath = WebUtility.HtmlEncode(storyHtmlPath);
        var statusText = statusOverride ?? (exitCode == 0 ? "Completed" : $"Completed with exit code {exitCode}");
        _geminiAnalysisBrowser.DocumentText = $$"""
<!doctype html>
<html>
<head>
<meta charset="utf-8">
<style>
body { font-family: Segoe UI, Arial, sans-serif; background: #f5f7fb; color: #1f2933; margin: 0; }
.page { padding: 24px; }
.card { background: #fff; border: 1px solid #d9e2ec; border-radius: 10px; padding: 18px 20px; box-shadow: 0 8px 20px rgba(15,23,42,.08); }
h1 { font-size: 20px; margin: 0 0 8px; color: #102a43; }
.meta { color: #52606d; font-size: 12px; margin-bottom: 18px; word-break: break-all; }
.response { font-size: 14px; line-height: 1.55; white-space: normal; }
pre { white-space: pre-wrap; font-family: Consolas, monospace; background: #f8fafc; border: 1px solid #e5e7eb; border-radius: 8px; padding: 12px; }
</style>
</head>
<body>
<div class="page"><div class="card">
<h1>{{WebUtility.HtmlEncode(story.Key)}} - Gemini Analysis</h1>
<div class="meta">{{WebUtility.HtmlEncode(statusText)}}<br>Story package: {{safePath}}</div>
<div class="response">{{safeResponse}}</div>
</div></div>
</body>
</html>
""";
    }

    private void HideGeminiAnalysisPanel()
    {
        _geminiAnalysisPanel.Visible = false;
        _geminiAnalysisBrowser.DocumentText = string.Empty;
        SetMainControlsEnabled(true);
        _promptTextBox.Focus();
    }

    private static string ConvertPlainTextToHtml(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "<p>No response was returned from Gemini CLI.</p>";
        }

        var encoded = WebUtility.HtmlEncode(value);
        encoded = Regex.Replace(encoded, @"^###\s+(.+)$", "<h3>$1</h3>", RegexOptions.Multiline);
        encoded = Regex.Replace(encoded, @"^##\s+(.+)$", "<h2>$1</h2>", RegexOptions.Multiline);
        encoded = Regex.Replace(encoded, @"^\*\s+(.+)$", "<li>$1</li>", RegexOptions.Multiline);
        encoded = Regex.Replace(encoded, @"(?s)(<li>.*?</li>(?:\s*<li>.*?</li>)*)", "<ul>$1</ul>");
        encoded = encoded.Replace("\r\n", "\n").Replace("\n\n", "</p><p>").Replace("\n", "<br>");
        return "<p>" + encoded + "</p>";
    }

    private static string MakeSafePathSegment(string value)
    {
        var cleaned = new string(value.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "jira-story" : cleaned;
    }

    private async Task ShowSelectedJiraStoryContentAsync()
    {
        if (GetSelectedJiraStory() is not { } story)
        {
            MessageBox.Show(this, "Please select one Jira story first.", "Manage Jira Story", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        PositionJiraStoryPreviewPanel();
        _jiraStoryPreviewPanel.Visible = true;
        _jiraStoryPreviewPanel.BringToFront();
        _jiraStoryPreviewTitleLabel.Text = $"{story.Key} - {story.Summary}";
        SetJiraPreviewHtml(BuildSimpleHtml("Loading story content...", "Please wait while Jira content is loaded."));

        await RunJiraStoryActionAsync($"Jira stories: loading {story.Key} content...", async () =>
        {
            SetJiraPreviewHtml(await _jiraService.GetStoryHtmlAsync(story.Key));
            _jiraStatusLabel.Text = $"Showing story content for {story.Key}";
        });
    }

    private void HideJiraStoryPreviewPanel()
    {
        _jiraStoryPreviewPanel.Visible = false;
        SetJiraPreviewHtml(string.Empty);
        _jiraStoryPanel.BringToFront();
        _jiraStoriesGrid.Focus();
    }

    private void SetJiraPreviewHtml(string html)
    {
        _jiraStoryPreviewBrowser.DocumentText = html;
    }

    private static string BuildSimpleHtml(string title, string body)
    {
        return $$"""
<!doctype html>
<html>
<head>
<meta charset="utf-8">
<style>
body { font-family: Segoe UI, Arial, sans-serif; background: #f5f7fb; color: #1f2933; margin: 0; }
.page { padding: 24px; }
.card { background: #fff; border: 1px solid #d9e2ec; border-radius: 10px; padding: 18px 20px; }
h1 { font-size: 20px; margin: 0 0 12px; }
p { line-height: 1.5; }
</style>
</head>
<body><div class="page"><div class="card"><h1>{{System.Net.WebUtility.HtmlEncode(title)}}</h1><p>{{System.Net.WebUtility.HtmlEncode(body)}}</p></div></div></body>
</html>
""";
    }

    private JiraWorkItem? GetSelectedJiraStory()
    {
        return _jiraStoriesGrid.SelectedRows.Count == 0
            ? null
            : _jiraStoriesGrid.SelectedRows[0].DataBoundItem as JiraWorkItem;
    }

    private void JiraStoriesGrid_CellMouseDown(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || e.RowIndex < 0)
        {
            return;
        }

        _jiraStoriesGrid.ClearSelection();
        _jiraStoriesGrid.Rows[e.RowIndex].Selected = true;
        _jiraStoriesGrid.CurrentCell = _jiraStoriesGrid.Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)];
        _jiraStorySelectionMenu.Show(_jiraStoriesGrid, e.Location);
    }

    private async Task OpenGitReviewAsync()
    {
        try
        {
            var repoPath = _repoPathTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(repoPath) || !Directory.Exists(repoPath))
            {
                MessageBox.Show(
                    this,
                    "Please select a valid repository folder first.",
                    "Repository Required",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            ShowGitReviewPanel();
            await RefreshGitReviewAsync();
        }
        catch (Exception ex)
        {
            Log("Git review error: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Review Git Repo", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowGitReviewPanel()
    {
        PositionGitReviewPanel();
        SetMainControlsEnabled(false);
        _gitReviewPanel.Visible = true;
        _gitReviewPanel.BringToFront();
        _gitChangedFilesListBox.Focus();
    }

    private void HideGitReviewPanel()
    {
        _gitReviewPanel.Visible = false;
        _loadedGitChangedFiles = Array.Empty<GitChangedFile>();
        _gitChangedFilesListBox.Items.Clear();
        _gitDiffViewer.Clear();
        SetMainControlsEnabled(true);
        _promptTextBox.Focus();
    }

    private async Task RefreshGitReviewAsync()
    {
        await RunGitReviewActionAsync("Reading git status...", async () =>
        {
            var repoPath = _repoPathTextBox.Text.Trim();
            var branchResult = await _gitService.GetCurrentBranchAsync(repoPath);
            _gitReviewBranchLabel.Text = branchResult.IsSuccess && !string.IsNullOrWhiteSpace(branchResult.Output)
                ? "Branch: " + branchResult.Output.Trim()
                : "Branch: unavailable";

            _loadedGitChangedFiles = await _gitService.GetChangedFilesAsync(repoPath);
            _gitChangedFilesListBox.Items.Clear();
            foreach (var file in _loadedGitChangedFiles)
            {
                _gitChangedFilesListBox.Items.Add(file.Display);
            }

            _gitReviewStatusLabel.Text = _loadedGitChangedFiles.Count == 0
                ? "Working tree is clean."
                : $"Found {_loadedGitChangedFiles.Count} changed file(s).";

            if (_loadedGitChangedFiles.Count == 0)
            {
                _gitDiffViewer.Clear();
            }
            else
            {
                _gitChangedFilesListBox.SelectedIndex = 0;
            }
        });
    }

    private async Task LoadSelectedGitDiffAsync()
    {
        if (!_gitReviewPanel.Visible)
        {
            return;
        }

        if (_gitChangedFilesListBox.SelectedIndex < 0 || _gitChangedFilesListBox.SelectedIndex >= _loadedGitChangedFiles.Count)
        {
            return;
        }

        var file = _loadedGitChangedFiles[_gitChangedFilesListBox.SelectedIndex];
        await RunGitReviewActionAsync($"Loading diff for {file.Path}...", async () =>
        {
            if (file.Status.Contains("??", StringComparison.Ordinal))
            {
                RenderNewFileDiff(file.Path);
                _gitReviewStatusLabel.Text = $"Showing new file content for {file.Path}";
                return;
            }

            var diff = await _gitService.GetDiffAsync(_repoPathTextBox.Text.Trim(), file.Path);
            if (diff.IsSuccess && !string.IsNullOrWhiteSpace(diff.Output))
            {
                RenderGitDiff(diff.Output);
                _gitReviewStatusLabel.Text = $"Showing unstaged diff for {file.Path}";
                return;
            }

            var stagedDiff = await _gitService.GetStagedDiffAsync(_repoPathTextBox.Text.Trim(), file.Path);
            if (stagedDiff.IsSuccess && !string.IsNullOrWhiteSpace(stagedDiff.Output))
            {
                RenderGitDiff(stagedDiff.Output);
                _gitReviewStatusLabel.Text = $"Showing staged diff for {file.Path}";
                return;
            }

            _gitDiffViewer.Text = "No text diff available for this file.";
            _gitReviewStatusLabel.Text = $"No text diff available for {file.Path}";
        });
    }

    private async Task RunGitReviewActionAsync(string status, Func<Task> action)
    {
        _gitReviewStatusLabel.Text = status;
        _gitReviewRefreshButton.Enabled = false;
        _gitChangedFilesListBox.Enabled = false;
        Cursor = Cursors.WaitCursor;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _gitReviewStatusLabel.Text = "Git review error: " + ex.Message;
            Log("Git review error: " + ex.Message);
        }
        finally
        {
            Cursor = Cursors.Default;
            _gitReviewRefreshButton.Enabled = true;
            _gitChangedFilesListBox.Enabled = true;
        }
    }

    private void RenderNewFileDiff(string relativePath)
    {
        var repoPath = _repoPathTextBox.Text.Trim();
        var fullPath = Path.GetFullPath(Path.Combine(repoPath, relativePath));
        var repoRoot = Path.GetFullPath(repoPath);
        if (!fullPath.StartsWith(repoRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            _gitDiffViewer.Text = "New file content could not be loaded safely.";
            return;
        }

        var lines = File.ReadAllLines(fullPath);
        var syntheticDiff = new List<string>
        {
            "diff --git a/" + relativePath + " b/" + relativePath,
            "new file mode 100644",
            "--- /dev/null",
            "+++ b/" + relativePath,
            "@@ new file @@"
        };
        syntheticDiff.AddRange(lines.Select(line => "+" + line));
        RenderGitDiff(string.Join(Environment.NewLine, syntheticDiff));
    }

    private void RenderGitDiff(string diff)
    {
        _gitDiffViewer.Clear();
        foreach (var line in diff.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            var foreColor = Color.FromArgb(30, 30, 30);
            var backColor = Color.White;
            var style = FontStyle.Regular;

            if (line.StartsWith("+", StringComparison.Ordinal) && !line.StartsWith("+++", StringComparison.Ordinal))
            {
                foreColor = Color.FromArgb(24, 94, 43);
                backColor = Color.FromArgb(221, 244, 228);
            }
            else if (line.StartsWith("-", StringComparison.Ordinal) && !line.StartsWith("---", StringComparison.Ordinal))
            {
                foreColor = Color.FromArgb(140, 32, 32);
                backColor = Color.FromArgb(255, 225, 225);
            }
            else if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                foreColor = Color.FromArgb(9, 83, 163);
                backColor = Color.FromArgb(229, 241, 255);
                style = FontStyle.Bold;
            }
            else if (line.StartsWith("diff ", StringComparison.Ordinal) || line.StartsWith("index ", StringComparison.Ordinal))
            {
                foreColor = Color.FromArgb(70, 70, 70);
                backColor = Color.FromArgb(238, 238, 238);
                style = FontStyle.Bold;
            }

            AppendGitDiffLine(line, foreColor, backColor, style);
        }
    }

    private void AppendGitDiffLine(string line, Color foreColor, Color backColor, FontStyle style)
    {
        var start = _gitDiffViewer.TextLength;
        _gitDiffViewer.AppendText(line + Environment.NewLine);
        _gitDiffViewer.Select(start, line.Length);
        _gitDiffViewer.SelectionColor = foreColor;
        _gitDiffViewer.SelectionBackColor = backColor;
        _gitDiffViewer.SelectionFont = new Font(_gitDiffViewer.Font, style);
        _gitDiffViewer.Select(_gitDiffViewer.TextLength, 0);
    }

    private void ShowSalesforceOrgSelectionPanel(IReadOnlyList<OrgInfo> orgs)
    {
        _loadedSalesforceOrgs = orgs;
        _salesforceOrgListBox.Items.Clear();

        foreach (var org in orgs)
        {
            _salesforceOrgListBox.Items.Add(org.ToString());
        }

        if (_salesforceOrgListBox.Items.Count > 0)
        {
            _salesforceOrgListBox.SelectedIndex = 0;
        }

        SetMainControlsEnabled(false);
        _salesforceOrgSelectionPanel.Visible = true;
        _salesforceOrgSelectionPanel.BringToFront();
        _salesforceOrgListBox.Focus();
    }

    private void SelectHighlightedSalesforceOrg()
    {
        if (_salesforceOrgListBox.SelectedIndex < 0 || _salesforceOrgListBox.SelectedIndex >= _loadedSalesforceOrgs.Count)
        {
            return;
        }

        var selectedOrg = _loadedSalesforceOrgs[_salesforceOrgListBox.SelectedIndex];
        _selectedSalesforceOrgAlias = string.IsNullOrWhiteSpace(selectedOrg.Alias)
            ? selectedOrg.Username
            : selectedOrg.Alias;
        SetStatusField(_salesforceOrgLabel, "Salesforce Org", _selectedSalesforceOrgAlias);
        Log($"Selected Salesforce org: {_selectedSalesforceOrgAlias}");
        HideSalesforceOrgSelectionPanel();
    }

    private void HideSalesforceOrgSelectionPanel()
    {
        _salesforceOrgSelectionPanel.Visible = false;
        _loadedSalesforceOrgs = Array.Empty<OrgInfo>();
        _salesforceOrgListBox.Items.Clear();
        SetMainControlsEnabled(true);
        _promptTextBox.Focus();
    }

    private void SetMainControlsEnabled(bool enabled)
    {
        _sendButton.Enabled = enabled && _isGeminiAuthenticated;
        _authMenuItem.Enabled = enabled;
        _quotaMenuItem.Enabled = enabled;
        _manageJiraStoryMenuItem.Enabled = enabled;
        _selectSalesforceOrgMenuItem.Enabled = enabled;
        _reviewGitRepoMenuItem.Enabled = enabled;
        _deployGitChangesMenuItem.Enabled = enabled;
        _browseButton.Enabled = enabled;
        _repoPathTextBox.Enabled = enabled;
        _approvalModeComboBox.Enabled = enabled;
        _modelComboBox.Enabled = enabled;
        _promptTextBox.Enabled = enabled;
    }

    private void SetOverlayControlsEnabled(bool enabled)
    {
        _salesforceOrgListBox.Enabled = enabled;
        _salesforceOrgSelectButton.Enabled = enabled;
        _salesforceOrgCancelButton.Enabled = enabled;
        _gitChangedFilesListBox.Enabled = enabled;
        _gitDiffViewer.Enabled = enabled;
        _gitReviewRefreshButton.Enabled = enabled;
        _gitReviewCloseButton.Enabled = enabled;
        _jiraSearchTextBox.Enabled = enabled;
        _jiraProjectTextBox.Enabled = enabled;
        _jiraSprintTextBox.Enabled = enabled;
        _jiraTypeComboBox.Enabled = enabled;
        _jiraStatusComboBox.Enabled = enabled;
        _jiraLeadConsultantComboBox.Enabled = enabled;
        _jiraStoriesGrid.Enabled = enabled;
        _jiraLoadButton.Enabled = enabled;
        _jiraCloseButton.Enabled = enabled;
        _jiraStoryPreviewCloseButton.Enabled = enabled;
        _geminiAnalysisCloseButton.Enabled = enabled;
    }

    private void BrowseButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Select Gemini CLI working folder",
            SelectedPath = Directory.Exists(_repoPathTextBox.Text) ? _repoPathTextBox.Text : @"C:\TRG Development\phoenix"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _repoPathTextBox.Text = dialog.SelectedPath;
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        _sendButton.Enabled = !busy && _isGeminiAuthenticated;
        _authMenuItem.Enabled = !busy;
        _quotaMenuItem.Enabled = !busy;
        _manageJiraStoryMenuItem.Enabled = !busy;
        _selectSalesforceOrgMenuItem.Enabled = !busy;
        _reviewGitRepoMenuItem.Enabled = !busy;
        _deployGitChangesMenuItem.Enabled = !busy;
        _stopMenuItem.Enabled = busy;
        _browseButton.Enabled = !busy;
        _repoPathTextBox.Enabled = !busy;
        _approvalModeComboBox.Enabled = !busy;
        _modelComboBox.Enabled = !busy;
        _promptTextBox.Enabled = !busy;
        SetOverlayControlsEnabled(!busy);
        _processingImage.Visible = busy;
        _statusLabel.Visible = busy && !string.IsNullOrWhiteSpace(status);
        _statusLabel.Text = busy && !string.IsNullOrWhiteSpace(status)
            ? status
            : string.Empty;
        if (!busy)
        {
            _processingImage.Visible = false;
        }
    }

    private void SetGeminiAuthenticated(bool authenticated)
    {
        _isGeminiAuthenticated = authenticated;
        _sendButton.Enabled = authenticated;
        _sendButton.Text = authenticated
            ? "Send"
            : "Send [please authenticate first]";
    }

    private string GetSelectedGeminiModel()
    {
        var selected = _modelComboBox.Text.Trim();
        return selected.Equals("Auto", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : selected;
    }

    private static bool IsAuthenticatedQuota(string quotaText)
    {
        if (string.IsNullOrWhiteSpace(quotaText))
        {
            return false;
        }

        if (quotaText.Contains("Quota unavailable", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return Regex.IsMatch(quotaText, @"User:\s*\S+", RegexOptions.IgnoreCase)
            || Regex.IsMatch(quotaText, @"\d+(?:\.\d+)?%\s+remaining", RegexOptions.IgnoreCase);
    }

    private void UpdateGeminiStatus(string quotaText)
    {
        var userMatch = Regex.Match(quotaText, @"User:\s*(.+)", RegexOptions.IgnoreCase);
        SetStatusField(_geminiUserLabel, "User", userMatch.Success ? userMatch.Groups[1].Value.Trim() : "--");

        var planMatch = Regex.Match(quotaText, @"Plan:\s*(.+)", RegexOptions.IgnoreCase);
        SetStatusField(_geminiPlanLabel, "Plan", planMatch.Success ? planMatch.Groups[1].Value.Trim() : "--");

        var modelMatch = Regex.Match(quotaText, @"Model:\s*(.+)", RegexOptions.IgnoreCase);
        SetStatusField(_geminiActiveModelLabel, "Running", modelMatch.Success ? modelMatch.Groups[1].Value.Trim() : "--");

        var versionMatch = Regex.Match(quotaText, @"Version:\s*(.+)", RegexOptions.IgnoreCase);
        SetStatusField(_geminiVersionLabel, "CLI", versionMatch.Success ? versionMatch.Groups[1].Value.Trim() : "--");

        SetStatusField(_geminiLastUpdatedLabel, "Last updated", DateTime.Now.ToString("g"));

        var match = Regex.Match(quotaText, @"(\d+(?:\.\d+)?)%\s+remaining", RegexOptions.IgnoreCase);
        if (!match.Success || !double.TryParse(match.Groups[1].Value, out var remaining))
        {
            _quotaBadgeLabel.Text = "Quota Left\n?";
            _quotaBadgeLabel.BackColor = Color.FromArgb(84, 92, 100);
            return;
        }

        var resetMatch = Regex.Match(quotaText, @"Reset:\s*(.+)", RegexOptions.IgnoreCase);
        _quotaBadgeLabel.Text = resetMatch.Success
            ? $"Quota Left\n{remaining:0}%\nReset {resetMatch.Groups[1].Value.Trim()}"
            : $"Quota Left\n{remaining:0}%";
        _quotaBadgeLabel.BackColor = remaining > 60
            ? Color.FromArgb(23, 98, 67)
            : remaining >= 30
                ? Color.FromArgb(184, 121, 20)
                : Color.FromArgb(174, 43, 43);
    }

    private void LoadProcessingImage()
    {
        var path = FirstExistingPath(
            Settings.Get("GEMINI_LOADING_GIF_PATH"),
            Settings.Get("EZBERP_LOADING_GIF_PATH"),
            @"C:\Users\s.zubair\Downloads\thinking.gif");

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            _processingImage.Image = Image.FromFile(path);
        }
        catch
        {
            _processingImage.Image = null;
        }
    }

    private static string FirstExistingPath(params string[] paths)
    {
        return paths.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path)) ?? string.Empty;
    }

    private void Log(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => Log(message));
            return;
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        _outputTextBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    private static Label MakeLabel(string text, int x, int y, int width)
    {
        return new Label { Text = text, Location = new Point(x, y), Size = new Size(width, 22) };
    }

    private static TextBox MakeTextBox(string text, int x, int y, int width)
    {
        return new TextBox { Text = text, Location = new Point(x, y), Size = new Size(width, 26) };
    }

    private static Button MakeButton(string text, int x, int y, int width)
    {
        return new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 28) };
    }

    private static TextBox MakeOverlayTextBox(string text, int x, int y, int width)
    {
        return new TextBox
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(width, 26),
            BackColor = Color.White,
            ForeColor = Color.Black
        };
    }

    private static ComboBox MakeOverlayComboBox(int x, int y, int width, params string[] values)
    {
        var comboBox = new ComboBox
        {
            Location = new Point(x, y),
            Size = new Size(width, 26),
            DropDownStyle = ComboBoxStyle.DropDown,
            BackColor = Color.White,
            ForeColor = Color.Black
        };
        comboBox.Items.AddRange(values.Cast<object>().ToArray());
        if (values.Length > 0)
        {
            comboBox.Text = values[0];
        }

        return comboBox;
    }

    private static RichTextBox MakeStatusField(string name, string value, int x, int y, int width)
    {
        var field = new RichTextBox
        {
            Location = new Point(x, y),
            Size = new Size(width, 18),
            BackColor = Color.FromArgb(210, 244, 220),
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            TabStop = false,
            ScrollBars = RichTextBoxScrollBars.None,
            WordWrap = false,
            DetectUrls = false,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
            ForeColor = Color.Black,
            ShortcutsEnabled = false
        };

        SetStatusField(field, name, value);
        return field;
    }

    private static void SetStatusField(RichTextBox field, string name, string value)
    {
        field.Clear();
        field.SelectionFont = new Font(field.Font, FontStyle.Bold);
        field.AppendText(name + ": ");
        field.SelectionFont = new Font(field.Font, FontStyle.Regular);
        field.AppendText(value);
        field.Select(0, 0);
    }
}
