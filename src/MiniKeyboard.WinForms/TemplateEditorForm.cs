using MiniKeyboard.Models;
using MiniKeyboard.Services;
using MiniKeyboard.ViewModels;
using MiniKeyboard.WinForms.Ui;

namespace MiniKeyboard.WinForms;

/// <summary>
/// Редактор шаблонов устройств (MK-15): список шаблонов, состав (кнопки/энкодеры),
/// имя, автослоты, валидация дублей, сохранение/удаление в %APPDATA%\templates.
/// </summary>
public sealed class TemplateEditorForm : Form
{
    private readonly TemplateEditorViewModel _vm = new();
    private readonly ThemedListBox _lstTpl = new();
    private readonly TextBox _txtName = new();
    private readonly ThemedListBox _lstControls = new();
    private readonly Label _err = new();
    private readonly Button _btnAddBtn = new();
    private readonly Button _btnAddEnc = new();
    private readonly Button _btnDelCtl = new();
    private readonly Button _btnNew = new();
    private readonly Button _btnSave = new();
    private readonly Button _btnDelete = new();
    private readonly Button _btnClose = new();

    public TemplateEditorForm()
    {
        Text = LangService.T("Редактор шаблонов");
        Size = new Size(560, 480);
        MinimumSize = new Size(520, 420);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(14, 22, 40);
        ForeColor = Color.FromArgb(230, 237, 247);
        Font = new Font("Segoe UI", 9f);

        // ---- левая колонка: шаблоны ----
        var lblList = new Label { Text = LangService.T("Шаблоны"), AutoSize = true, Location = new Point(12, 12) };
        _lstTpl.Dock = DockStyle.None;
        _lstTpl.Location = new Point(12, 34);
        _lstTpl.Size = new Size(210, 300);
        _lstTpl.BorderStyle = BorderStyle.FixedSingle;
        _lstTpl.DisplayMember = "Name";
        _lstTpl.TranslateItems = true; // MK-41
        _lstTpl.ApplyTheme();
        _lstTpl.SelectedIndexChanged += (_, _) =>
        {
            if (_syncing) return;
            _vm.Selected = _lstTpl.SelectedItem as DeviceTemplate;
            SyncFromVm();
        };

        _btnNew.Text = LangService.T("＋ Новый");
        _btnNew.Location = new Point(12, 342);
        _btnNew.Size = new Size(100, 30);
        _btnNew.Click += (_, _) => { _vm.NewTemplate(); SyncFromVm(); };

        _btnDelete.Text = LangService.T("Удалить");
        _btnDelete.Location = new Point(122, 342);
        _btnDelete.Size = new Size(100, 30);
        _btnDelete.Click += (_, _) =>
        {
            if (_vm.Selected is null) return;
            if (MessageBox.Show(this,
                string.Format(LangService.T("Удалить шаблон «{0}»?"), _vm.Selected.Name),
                LangService.T("Удаление"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _vm.DeleteSelected();
            SyncFromVm();
        };

        // ---- правая колонка: имя + состав ----
        var lblName = new Label { Text = LangService.T("Имя шаблона"), AutoSize = true, Location = new Point(240, 12) };
        _txtName.Location = new Point(240, 34);
        _txtName.Size = new Size(288, 26);
        _txtName.BackColor = Color.FromArgb(11, 18, 32);
        _txtName.ForeColor = Color.FromArgb(230, 237, 247);
        _txtName.BorderStyle = BorderStyle.FixedSingle;
        _txtName.TextChanged += (_, _) =>
        {
            if (_syncing || _vm.Selected is null) return;
            _vm.RenameSelected(_txtName.Text);
            SyncListOnly();
        };

        var lblCtl = new Label { Text = LangService.T("Состав (кнопки и крутилки)"), AutoSize = true, Location = new Point(240, 68) };
        _lstControls.Location = new Point(240, 90);
        _lstControls.Size = new Size(288, 244);
        _lstControls.BorderStyle = BorderStyle.FixedSingle;
        _lstControls.TranslateItems = true; // MK-41: «Кнопка 1» → «Button 1»
        _lstControls.ApplyTheme();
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
            };
            var txt = new TextBox { Left = 12, Top = 12, Width = 296, Text = def.Label };
            var ok = new Button { Text = LangService.T("ОК"), Left = 140, Top = 52, Width = 80, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = LangService.T("Отмена"), Left = 228, Top = 52, Width = 80, DialogResult = DialogResult.Cancel };
            dlg.Controls.AddRange(new Control[] { txt, ok, cancel });
            dlg.AcceptButton = ok;
            dlg.CancelButton = cancel;
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _vm.RenameControl(def, txt.Text);
                SyncFromVm();
            }
        };

        _btnAddBtn.Text = LangService.T("＋ Кнопка");
        _btnAddBtn.Location = new Point(240, 342);
        _btnAddBtn.Size = new Size(92, 30);
        _btnAddBtn.Click += (_, _) => { _vm.AddButton(); SyncFromVm(); };

        _btnAddEnc.Text = LangService.T("＋ Крутилка");
        _btnAddEnc.Location = new Point(338, 342);
        _btnAddEnc.Size = new Size(92, 30);
        _btnAddEnc.Click += (_, _) => { _vm.AddEncoder(); SyncFromVm(); };

        _btnDelCtl.Text = LangService.T("− Убрать");
        _btnDelCtl.Location = new Point(436, 342);
        _btnDelCtl.Size = new Size(92, 30);
        _btnDelCtl.Click += (_, _) =>
        {
            if (_lstControls.SelectedItem is ControlDef def) { _vm.RemoveControl(def); SyncFromVm(); }
        };

        // ---- низ: ошибка + кнопки ----
        _err.AutoSize = false;
        _err.Location = new Point(12, 382);
        _err.Size = new Size(360, 40);
        _err.ForeColor = Color.FromArgb(248, 113, 113);

        _btnSave.Text = LangService.T("Сохранить");
        _btnSave.Location = new Point(378, 384);
        _btnSave.Size = new Size(100, 32);
        _btnSave.Click += (_, _) => { if (_vm.SaveSelected()) SyncFromVm(); };

        _btnClose.Text = LangService.T("Закрыть");
        _btnClose.Location = new Point(484, 384);
        _btnClose.Size = new Size(70, 32);
        _btnClose.Click += (_, _) => Close();

        Controls.AddRange(new Control[]
        {
            lblList, _lstTpl, _btnNew, _btnDelete,
            lblName, _txtName, lblCtl, _lstControls,
            _btnAddBtn, _btnAddEnc, _btnDelCtl,
            _err, _btnSave, _btnClose,
        });

        SyncFromVm();
    }

    private bool _syncing;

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
            _err.Text = LangService.T(_vm.ErrorMessage); // MK-41: ключ — в VM, перевод — здесь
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
