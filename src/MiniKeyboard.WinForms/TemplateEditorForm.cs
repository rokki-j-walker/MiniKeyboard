using MiniKeyboard.Models;
using MiniKeyboard.Services;
using MiniKeyboard.ViewModels;
using MiniKeyboard.WinForms.Ui;

namespace MiniKeyboard.WinForms;

/// <summary>
/// Редактор шаблонов устройств (MK-15, вёрстка MK-38): докинг-раскладка
/// (адаптивна к DPI/размеру окна), кнопки в стиле приложения (FlatButton),
/// состав (кнопки/энкодеры), авто-слоты, валидация дублей слотов.
/// </summary>
public sealed class TemplateEditorForm : Form
{
    private readonly TemplateEditorViewModel _vm = new();
    private readonly ThemedListBox _lstTpl = new();
    private readonly TextBox _txtName = new();
    private readonly ThemedListBox _lstControls = new();
    private readonly Label _err = new();
    private readonly FlatButton _btnAddBtn = new();
    private readonly FlatButton _btnAddEnc = new();
    private readonly FlatButton _btnDelCtl = new();
    private readonly FlatButton _btnNew = new();
    private readonly FlatButton _btnSave = new();
    private readonly FlatButton _btnDelete = new();
    private readonly FlatButton _btnClose = new();
    private bool _syncing;

    public TemplateEditorForm()
    {
        Text = LangService.T("Редактор шаблонов");
        Size = new Size(640, 540);
        MinimumSize = new Size(560, 460); // MK-38: окно масштабируется
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(14, 22, 40);
        ForeColor = Color.FromArgb(230, 237, 247);
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi; // MK-38: DPI 125/150%

        // ---- нижняя панель: ошибка + действия (Dock=Bottom, всегда видна) ----
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(8) };
        _err.Dock = DockStyle.Fill;
        _err.TextAlign = ContentAlignment.MiddleLeft;
        _err.ForeColor = Color.FromArgb(248, 113, 113);
        _btnClose.Dock = DockStyle.Right;
        _btnClose.Width = 96;
        _btnSave.Dock = DockStyle.Right;
        _btnSave.Width = 120;
        _btnSave.Style = FlatButton.Variant.Primary;
        bottom.Controls.AddRange(new Control[] { _err, _btnSave, _btnClose });

        // ---- левая колонка: шаблоны (Dock=Left) ----
        var left = new Panel { Dock = DockStyle.Left, Width = 230, Padding = new Padding(8) };
        var lblList = new Label { Text = LangService.T("Шаблоны"), Dock = DockStyle.Top, Height = 22, Padding = new Padding(0, 4, 0, 0) };
        _lstTpl.Dock = DockStyle.Fill;
        _lstTpl.BorderStyle = BorderStyle.FixedSingle;
        _lstTpl.DisplayMember = "Name";
        _lstTpl.TranslateItems = true; // MK-41
        var leftBtns = new Panel { Dock = DockStyle.Bottom, Height = 36 };
        _btnNew.Text = LangService.T("＋ Новый");
        _btnNew.Dock = DockStyle.Left;
        _btnNew.Width = 106;
        _btnDelete.Dock = DockStyle.Left;
        _btnDelete.Width = 106;
        leftBtns.Controls.AddRange(new Control[] { _btnNew, _btnDelete });
        left.Controls.AddRange(new Control[] { lblList, _lstTpl, leftBtns });

        // ---- правая часть: имя + состав + действия элементов (Dock=Fill) ----
        var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        var lblName = new Label { Text = LangService.T("Имя шаблона"), Dock = DockStyle.Top, Height = 22, Padding = new Padding(0, 4, 0, 0) };
        _txtName.Dock = DockStyle.Top;
        _txtName.Height = 30;
        _txtName.BorderStyle = BorderStyle.FixedSingle;
        var lblCtl = new Label { Text = LangService.T("Состав (кнопки и крутилки)"), Dock = DockStyle.Top, Height = 24, Padding = new Padding(0, 8, 0, 0) };
        _lstControls.Dock = DockStyle.Fill;
        _lstControls.BorderStyle = BorderStyle.FixedSingle;
        _lstControls.TranslateItems = true; // MK-41: «Кнопка 1» → «Button 1»
        var ctlBtns = new Panel { Dock = DockStyle.Bottom, Height = 36 };
        _btnAddBtn.Text = LangService.T("＋ Кнопка");
        _btnAddBtn.Dock = DockStyle.Left;
        _btnAddBtn.Width = 110;
        _btnAddEnc.Text = LangService.T("＋ Крутилка");
        _btnAddEnc.Dock = DockStyle.Left;
        _btnAddEnc.Width = 110;
        _btnDelCtl.Text = LangService.T("− Убрать");
        _btnDelCtl.Dock = DockStyle.Left;
        _btnDelCtl.Width = 110;
        ctlBtns.Controls.AddRange(new Control[] { _btnAddBtn, _btnAddEnc, _btnDelCtl });
        right.Controls.AddRange(new Control[] { lblName, _txtName, lblCtl, _lstControls, ctlBtns });

        Controls.AddRange(new Control[] { bottom, left, right });

        WireEvents();
        _lstTpl.ApplyTheme();
        _lstControls.ApplyTheme();
        SyncFromVm();
    }

    private void WireEvents()
    {
        _lstTpl.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            _vm.Selected = _lstTpl.SelectedItem as DeviceTemplate;
            SyncFromVm();
        };

        _txtName.TextChanged += (_, _) =>
        {
            if (_syncing || _vm.Selected is null) return;
            _vm.RenameSelected(_txtName.Text);
            SyncListOnly();
        };

        _btnNew.Click += (_, _) => { _vm.NewTemplate(); SyncFromVm(); };

        _btnDelete.Click += (_, _) =>
        {
            if (_vm.Selected is null) return;
            if (MessageBox.Show(this,
                string.Format(LangService.T("Удалить шаблон «{0}»?"), _vm.Selected.Name),
                LangService.T("Удаление"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _vm.DeleteSelected();
            SyncFromVm();
        };

        _btnAddBtn.Click += (_, _) => { _vm.AddButton(); SyncFromVm(); };
        _btnAddEnc.Click += (_, _) => { _vm.AddEncoder(); SyncFromVm(); };

        _btnDelCtl.Click += (_, _) =>
        {
            if (_lstControls.SelectedItem is ControlDef def) { _vm.RemoveControl(def); SyncFromVm(); }
        };

        _lstControls.SelectedIndexChanged += (_, _) =>
        {
            // MK-37.1: кнопка «− Убрать» активируется при выборе элемента
            if (_syncing) return;
            _btnDelCtl.Enabled = _vm.HasSelection && _lstControls.SelectedItem is ControlDef;
        };

        // MK-37.3: двойной клик — переименовать кнопку/крутилку
        _lstControls.MouseDoubleClick += (_, _) =>
        {
            if (_lstControls.SelectedItem is not ControlDef def) return;
            using var dlg = new Form
            {
                Text = LangService.T("Переименовать элемент"),
                Size = new Size(340, 140),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = BackColor,
                ForeColor = ForeColor,
                Font = Font,
            };
            var txt = new TextBox { Left = 12, Top = 12, Width = 296, Text = def.Label };
            var ok = new FlatButton { Text = LangService.T("ОК"), Left = 140, Top = 52, Width = 80, Height = 30, Style = FlatButton.Variant.Primary };
            ok.Click += (_, _) => { _vm.RenameControl(def, txt.Text); dlg.DialogResult = DialogResult.OK; };
            var cancel = new FlatButton { Text = LangService.T("Отмена"), Left = 228, Top = 52, Width = 80, Height = 30, Style = FlatButton.Variant.Ghost };
            cancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
            dlg.Controls.AddRange(new Control[] { txt, ok, cancel });
            dlg.AcceptButton = ok;
            dlg.CancelButton = cancel;
            if (dlg.ShowDialog(this) == DialogResult.OK) SyncFromVm();
        };

        _btnSave.Click += (_, _) => { if (_vm.SaveSelected()) SyncFromVm(); };
        _btnClose.Click += (_, _) => Close();
    }

    /// <summary>MK-37.6: предупреждение о несохранённых изменениях при закрытии.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_vm.IsDirty &&
            MessageBox.Show(this, LangService.T("Есть несохранённые изменения шаблона. Закрыть без сохранения?"),
                LangService.T("Редактор шаблонов"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
                != DialogResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        base.OnFormClosing(e);
    }

    /// <summary>Синхронизация UI из VM (после любой операции).</summary>
    private void SyncFromVm()
    {
        _syncing = true;
        try
        {
            _lstTpl.DataSource = null;
            _lstTpl.DataSource = _vm.Templates.ToList();
            _lstTpl.SelectedItem = _vm.Selected;

            bool sel = _vm.HasSelection;
            _txtName.Text = _vm.Selected?.Name ?? "";
            _txtName.Enabled = sel;
            _lstControls.DataSource = null;
            _lstControls.DataSource = _vm.Controls.ToList();
            _lstControls.DisplayMember = nameof(ControlDef.Label);

            _btnAddBtn.Enabled = sel;
            _btnAddEnc.Enabled = sel;
            _btnDelCtl.Enabled = sel && _lstControls.SelectedItem is not null;
            _btnSave.Enabled = sel;
            _btnDelete.Enabled = _vm.CanDelete;
            _err.Text = LangService.T(_vm.ErrorMessage);
            _err.ForeColor = _vm.ErrorMessage.Length > 0
                ? Color.FromArgb(248, 113, 113) : Color.FromArgb(74, 222, 128);
        }
        finally { _syncing = false; }
    }

    /// <summary>Только список шаблонов (после переименования).</summary>
    private void SyncListOnly()
    {
        _syncing = true;
        try
        {
            _lstTpl.DataSource = null;
            _lstTpl.DataSource = _vm.Templates.ToList();
            _lstTpl.SelectedItem = _vm.Selected;
            _err.Text = LangService.T(_vm.ErrorMessage);
            _err.ForeColor = _vm.ErrorMessage.Length > 0
                ? Color.FromArgb(248, 113, 113) : Color.FromArgb(74, 222, 128);
        }
        finally { _syncing = false; }
    }
}
