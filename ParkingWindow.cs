namespace YaPark;

static class Program
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.Run(new ParkingWindow());
    }
}

public class ParkingWindow : Form
{
    static readonly Color Dark = Hex("#0b0d14"), Back = Hex("#12141d"), Surface = Hex("#1c1f2b"),
        Accent = Hex("#6366f1"), Green = Hex("#10b981"), Red = Hex("#f43f5e"),
        Orange = Hex("#f59e0b"), Gray = Hex("#8b90a3");
    static Color Hex(string code) => ColorTranslator.FromHtml(code);

    readonly Parking parking = new(Path.Combine(AppContext.BaseDirectory, "parking.json"));
    readonly Panel content = new() { Dock = DockStyle.Fill, Padding = new Padding(20) };
    readonly List<(Button Menu, Panel Page)> pages = new();
    readonly Button[] spots = new Button[Parking.TotalSpots];
    readonly TextBox plate = new() { Width = 160 }, query = new() { Width = 220 };
    readonly ComboBox kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    readonly DateTimePicker dateFrom = new() { Value = DateTime.Today.AddDays(-6), Format = DateTimePickerFormat.Short };
    readonly DateTimePicker dateTo = new() { Format = DateTimePickerFormat.Short };
    readonly DataGridView table = new() { Dock = DockStyle.Fill };
    readonly Panel chart = new() { Dock = DockStyle.Fill, BackColor = Surface };
    Label free, busy, today, rIn, rOut, rMoney, rLoad;
    Report report;
    int chosen;

    public ParkingWindow()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "YaPark — управление парковкой";
        Font = new Font("Segoe UI", 10);
        BackColor = Back;
        ForeColor = Color.White;
        ClientSize = new Size(1200, 760);
        MinimumSize = new Size(1100, 720);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = MakeIcon();

        var side = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 200, BackColor = Dark,
            FlowDirection = FlowDirection.TopDown, Padding = new Padding(10) };
        side.Controls.Add(new Label { Text = "🅿 YaPark", AutoSize = true,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), Margin = new Padding(8, 12, 0, 24) });
        Controls.Add(content);
        Controls.Add(side);

        AddPage(side, "Парковка", ParkingPage());
        AddPage(side, "Журнал", JournalPage());
        AddPage(side, "Отчёты", ReportPage());
        ResumeLayout(false);
        PerformLayout();

        var timer = new System.Windows.Forms.Timer { Interval = 30000, Enabled = true };
        timer.Tick += (s, e) => RefreshAll();
        Show(0);
        RefreshAll();
    }

    static Icon MakeIcon()
    {
        var image = new Bitmap(32, 32);
        using var g = Graphics.FromImage(image);
        g.Clear(Accent);
        using var font = new Font("Segoe UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);
        g.DrawString("P", font, Brushes.White, 7, 3);
        return Icon.FromHandle(image.GetHicon());
    }

    Button MakeButton(string text, Color color, Action action)
    {
        var button = new Button { Text = text, BackColor = color, ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat, Size = new Size(150, 36), Cursor = Cursors.Hand };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (s, e) =>
        {
            try { action(); }
            catch (Exception ex) when (ex is ArgumentException or IOException)
            {
                MessageBox.Show(ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        return button;
    }

    void AddPage(Control side, string name, Panel page)
    {
        int index = pages.Count;
        var menu = MakeButton(name, Dark, () => Show(index));
        menu.Size = new Size(176, 44);
        side.Controls.Add(menu);
        page.Dock = DockStyle.Fill;
        content.Controls.Add(page);
        pages.Add((menu, page));
    }

    void Show(int index)
    {
        for (int i = 0; i < pages.Count; i++)
        {
            pages[i].Page.Visible = i == index;
            pages[i].Menu.BackColor = i == index ? Accent : Dark;
        }
        RefreshAll();
    }

    static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 8, 0, 0) };
        row.Controls.AddRange(items);
        return row;
    }

    static Label Caption(string text) =>
        new() { Text = text, AutoSize = true, ForeColor = Gray, Margin = new Padding(6, 8, 6, 0) };

    static Label Card(TableLayoutPanel row, string title, Color color)
    {
        var box = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(12, 6, 6, 6) };
        var value = new Label { Dock = DockStyle.Fill, ForeColor = color,
            Font = new Font("Segoe UI", 20, FontStyle.Bold) };
        box.Controls.Add(value);
        box.Controls.Add(new Label { Text = title, Dock = DockStyle.Top, ForeColor = Gray });
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        row.Controls.Add(box);
        return value;
    }

    static TableLayoutPanel Cards(int count) =>
        new() { Dock = DockStyle.Top, Height = 90, ColumnCount = count, RowCount = 1 };

    Panel ParkingPage()
    {
        var page = new Panel();
        var cards = Cards(4);
        free = Card(cards, "Свободно мест", Green);
        busy = Card(cards, "Занято", Red);
        today = Card(cards, "Выручка сегодня", Accent);
        Card(cards, "Тариф в час", Orange).Text = $"{Parking.HourPrice} руб.";

        kind.Items.AddRange(Parking.Kinds.Keys.ToArray<object>());
        kind.SelectedIndex = 0;
        var enter = MakeButton("Въезд", Green, CarEnter);
        var form = Row(Caption("Номер"), plate, kind, enter, MakeButton("Выезд", Red, CarLeave));
        plate.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; enter.PerformClick(); }
        };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 5 };
        for (int i = 0; i < 6; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 6));
        for (int i = 0; i < 5; i++) grid.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
        for (int i = 0; i < spots.Length; i++)
        {
            int number = i + 1;
            spots[i] = MakeButton("", Green, () => Pick(number));
            spots[i].Dock = DockStyle.Fill;
            grid.Controls.Add(spots[i]);
        }
        page.Controls.AddRange(new Control[] { grid, form, cards });
        return page;
    }

    void Pick(int number)
    {
        var visit = parking.Active(number);
        if (visit != null) plate.Text = visit.Plate;
        else { chosen = number; plate.Focus(); RefreshAll(); }
    }

    void CarEnter()
    {
        int spot = parking.Enter(plate.Text, kind.Text, chosen);
        chosen = 0;
        plate.Clear();
        RefreshAll();
        MessageBox.Show($"Займите место № {spot}", "Въезд");
    }

    void CarLeave()
    {
        var visit = parking.Find(plate.Text);
        var now = DateTime.Now;
        var time = now - visit.Entry;
        string receipt = $"Номер: {visit.Plate}\nМесто: {visit.Spot}\nВъезд: {visit.Entry:g}\n" +
            $"Стоянка: {(int)time.TotalHours} ч {time.Minutes} мин\n\n" +
            $"К ОПЛАТЕ: {Parking.CalcCost(visit.Entry, now, visit.Kind):0.##} руб.\n\nПодтвердить выезд?";
        if (MessageBox.Show(receipt, "Квитанция", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        parking.Leave(visit, now);
        plate.Clear();
        RefreshAll();
    }

    Panel JournalPage()
    {
        var page = new Panel();
        var export = MakeButton("Экспорт в CSV", Accent, () =>
        {
            using var dialog = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "journal.csv" };
            if (dialog.ShowDialog() == DialogResult.OK) parking.ExportCsv(dialog.FileName);
        });
        query.TextChanged += (s, e) => FillTable();

        table.ReadOnly = true;
        table.AllowUserToAddRows = false;
        table.RowHeadersVisible = false;
        table.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        table.BackgroundColor = Surface;
        table.BorderStyle = BorderStyle.None;
        table.EnableHeadersVisualStyles = false;
        table.DefaultCellStyle.BackColor = Surface;
        table.DefaultCellStyle.ForeColor = Color.White;
        table.DefaultCellStyle.SelectionBackColor = Accent;
        table.ColumnHeadersDefaultCellStyle.BackColor = Dark;
        table.ColumnHeadersDefaultCellStyle.ForeColor = Gray;
        foreach (var name in new[] { "Номер", "Тип", "Место", "Въезд", "Выезд", "Стоимость" })
            table.Columns.Add(name, name);

        page.Controls.AddRange(new Control[] { table, Row(Caption("Поиск по номеру"), query, export) });
        return page;
    }

    void FillTable()
    {
        table.Rows.Clear();
        foreach (var v in parking.Search(query.Text))
            table.Rows.Add(v.Plate, v.Kind, v.Spot, v.Entry.ToString("g"),
                v.Exit?.ToString("g") ?? "на парковке", v.Exit == null ? "—" : $"{v.Cost:0.##}");
    }

    Panel ReportPage()
    {
        var page = new Panel();
        var cards = Cards(4);
        rIn = Card(cards, "Въездов", Accent);
        rOut = Card(cards, "Выездов", Orange);
        rMoney = Card(cards, "Выручка, руб.", Green);
        rLoad = Card(cards, "Загрузка", Red);
        var period = Row(Caption("С"), dateFrom, Caption("по"), dateTo, MakeButton("Сформировать", Accent, BuildReport));
        chart.Paint += DrawChart;
        chart.Resize += (s, e) => chart.Invalidate();
        page.Controls.AddRange(new Control[] { chart, cards, period });
        return page;
    }

    void BuildReport()
    {
        report = parking.MakeReport(dateFrom.Value, dateTo.Value);
        rIn.Text = report.Entries.ToString();
        rOut.Text = report.Exits.ToString();
        rMoney.Text = $"{report.Revenue:0.##}";
        rLoad.Text = $"{report.Load:0.0} %";
        chart.Invalidate();
    }

    void DrawChart(object sender, PaintEventArgs e)
    {
        if (report == null) return;
        var days = report.Days.TakeLast(31).ToList();
        float step = (chart.Width - 40f) / days.Count;
        float max = Math.Max(1, (float)days.Max(d => d.Value));
        float bottom = chart.Height - 40;
        using var brush = new SolidBrush(Accent);
        for (int i = 0; i < days.Count; i++)
        {
            float x = 20 + i * step, height = (bottom - 50) * (float)days[i].Value / max;
            e.Graphics.FillRectangle(brush, x + step * .15f, bottom - height, step * .7f, height);
            e.Graphics.DrawString($"{days[i].Key:dd}", Font, Brushes.Gray, x + step * .3f, bottom + 8);
            if (days[i].Value > 0)
                e.Graphics.DrawString($"{days[i].Value:0}", Font, Brushes.White, x + step * .2f, bottom - height - 24);
        }
    }

    void RefreshAll()
    {
        if (spots[0] == null || pages.Count < 3) return;
        for (int i = 0; i < spots.Length; i++)
        {
            var v = parking.Active(i + 1);
            if (v == null)
            {
                spots[i].Text = $"№ {i + 1}\nСвободно";
                spots[i].BackColor = chosen == i + 1 ? Accent : Green;
                continue;
            }
            var time = DateTime.Now - v.Entry;
            spots[i].Text = $"№ {i + 1} · {v.Kind}\n{v.Plate}\n{(int)time.TotalHours} ч {time.Minutes} м";
            spots[i].BackColor = Red;
        }
        free.Text = (Parking.TotalSpots - parking.Occupied).ToString();
        busy.Text = parking.Occupied.ToString();
        today.Text = $"{parking.MakeReport(DateTime.Today, DateTime.Today).Revenue:0.##} руб.";
        FillTable();
        if (dateFrom.Value.Date <= dateTo.Value.Date) BuildReport();
    }
}
