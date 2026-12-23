using System.Drawing;
using System.Windows.Forms;

namespace NPCodex.Desktop;

/// <summary>Opt-in per application window; standard Windows message boxes are unchanged.</summary>
internal static class WindowPlacement
{
    private static readonly WindowPlacementStore Store = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NPCodex", "WindowLayout"));

    internal static void Attach(Form form, string key, Control? owner = null)
    {
        var saved = Store.Load(key);
        bool sizable = form.FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow;
        bool canMaximize = sizable && form.MaximizeBox;

        if (saved is not null)
        {
            // Set Manual before the initial show so WinForms doesn't center a
            // previously positioned dialog over its current owner.
            var defaultSize = form.Size;
            var desired = saved.Bounds;
            if (!sizable) desired.Size = defaultSize;
            var fallback = owner is null
                ? Screen.PrimaryScreen ?? Screen.FromRectangle(form.Bounds)
                : Screen.FromControl(owner);
            var areas = Screen.AllScreens.Select(screen => screen.WorkingArea).ToArray();
            var bounds = WindowPlacementGeometry.Fit(desired,
                sizable ? form.MinimumSize : defaultSize, areas, fallback.WorkingArea);
            form.StartPosition = FormStartPosition.Manual;
            form.Bounds = bounds;
            // Normal bounds must be installed before maximizing on that monitor.
            if (canMaximize && saved.Maximized)
                form.WindowState = FormWindowState.Maximized;
        }

        // Minimizing should neither save the iconic window's bounds nor make
        // the next launch start minimized. Remember the previous visible state.
        var lastVisibleState = form.WindowState == FormWindowState.Maximized
            ? FormWindowState.Maximized : FormWindowState.Normal;
        void RememberVisibleState()
        {
            if (form.WindowState != FormWindowState.Minimized)
                lastVisibleState = form.WindowState;
        }
        form.Resize += (_, _) => RememberVisibleState();
        WindowPlacementSettings? closingPlacement = null;
        form.FormClosing += (_, _) =>
        {
            RememberVisibleState();
            Rectangle normalBounds = form.WindowState == FormWindowState.Normal
                ? form.Bounds : form.RestoreBounds;
            closingPlacement = WindowPlacementSettings.From(normalBounds,
                canMaximize && lastVisibleState == FormWindowState.Maximized);
        };
        // Don't save a cancelled close. Save both OK and Cancel dialog exits,
        // because placement is independent of whether campaign changes were made.
        form.FormClosed += (_, _) =>
        {
            if (closingPlacement is { IsValid: true })
                Store.Save(key, closingPlacement);
        };
    }
}
