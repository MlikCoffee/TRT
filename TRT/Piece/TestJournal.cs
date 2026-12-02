// Minimal NX journal: shows a message box.
// Purpose: verify that NX can run a .cs journal at all.
using System;
using NXOpen;

public class TestJournal
{
    public static void Main()
    {
        try
        {
            Session theSession = Session.GetSession();
            UI theUI = UI.GetUI();
            theUI.NXMessageBox.Show(
                "Journal Test",
                NXMessageBox.DialogType.Information,
                "Journal executed successfully.\r\nNX version: " + theSession.GetEnvironmentVariableValue("UGII_FULL_VERSION"));
        }
        catch (Exception ex)
        {
            UI.GetUI().NXMessageBox.Show("Journal Test", NXMessageBox.DialogType.Error, ex.ToString());
        }
    }

    public static int GetUnloadOption(string arg)
    {
        return System.Convert.ToInt32(Session.LibraryUnloadOption.Immediately);
    }

    public static void UnloadLibrary(string arg)
    {
    }
}
