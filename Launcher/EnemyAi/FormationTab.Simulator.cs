using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// The simulator of the formation: the same toolbar as the Enemy AI simulator (transport, Heal, Edit points, the Tested unit panel,
// "?") over the canvas, where the formation flies with its leader.
internal sealed partial class FormationTab
{
    private SimToolbar simBar = null!;

    private Control BuildPreview()
    {
        var preview = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 0, 8, 0) };
        simBar = new SimToolbar { Dock = DockStyle.Top };
        simBar.PlayingChanged += () => canvas.Playing = simBar.Playing;
        simBar.RestartClicked += () => canvas.ResetView();
        simBar.SpeedChanged += () => canvas.SpeedScale = simBar.Speed;

        var motion = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        motion.Items.AddRange(new object[] { L.T("Flies in a circle"), L.T("Stands still"), L.T("Goes where I click") });
        motion.SelectedIndex = 0;
        motion.SelectedIndexChanged += (_, _) => canvas.Motion = motion.SelectedIndex;
        var damage = FormationFields.Number(25, 1, 100, 5);
        damage.ValueChanged += (_, _) => canvas.ClickDamage = (float)damage.Value / 100f;
        var drain = FormationFields.Number(0, 0, 100, 1);
        drain.ValueChanged += (_, _) => canvas.DrainPerSecond = (float)drain.Value / 100f;
        var respawn = new ThemedCheckBox { Text = L.T("Comes back after dying"), AutoSize = true, Checked = true, Margin = new Padding(3, 6, 3, 3) };
        respawn.CheckedChanged += (_, _) => canvas.AutoRespawn = respawn.Checked;

        var tip = context.ToolTip;
        tip.SetToolTip(motion, L.T("How the leader moves in the test. Circle is the default. Stands still parks it. Goes where I click flies it to the point you click, unless Edit points is on."));
        tip.SetToolTip(damage, L.T("How much health a right click takes from the piece under the cursor (percent)."));
        tip.SetToolTip(drain, L.T("The pieces lose this percent of their health every second, so you can try shields and kill-all links."));
        tip.SetToolTip(respawn, L.T("A dead piece comes back after a moment, so the same link can fire again."));

        simBar.AddAction(L.T("Heal"), L.T("Puts every piece back to full health and lets the links run again."), () => canvas.Heal());
        simBar.AddAction(L.T("Reset view"), L.T("Puts the zoom and the position of the grid back to the first view. The wheel zooms and a right or middle drag moves the view."), () => canvas.ResetCamera());
        simBar.AddEditToggle(L.T("Edit points"), L.T("Click the grid to add a point. Drag a point to move it. Right click a point to remove it."),
            false, on => canvas.EditPoints = on);
        simBar.AddPanel(() => L.T("Tested unit"), L.T("How the leader moves in the test, the health the pieces lose and what a right click takes."),
            SimToolbar.Fields(SimToolbar.Pair(L.T("Leader moves"), motion), SimToolbar.Pair(L.T("Right click takes %"), damage), SimToolbar.Pair(L.T("Health lost %/s"), drain), respawn));
        simBar.MouseHelp = L.T("Leader moves = Goes where I click: a left click on the grid sends the leader there.\nEdit points on: a click on the grid adds a point, a drag moves it, a right click removes it.\nRight click on a piece: hit it (the Tested unit panel says how much).\nRight drag or middle drag: move the view.\nWheel: zoom. Reset view puts it back.");

        preview.Controls.Add(canvas);
        preview.Controls.Add(simBar);
        return preview;
    }
}
