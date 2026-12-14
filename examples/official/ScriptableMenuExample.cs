/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>A small multi-page menu. Sub-pages show a Back button that returns to the main page.</summary>
/// <remarks>Chat /menu to open it.</remarks>
public class ScriptableMenuExample : SceneObjectScript
{
    private static readonly string[] MainItems = { "Settings", "Scoreboard", "Close" };
    private static readonly string[] SettingsItems = { "Music on", "Music off", "Show hints" };
    private static readonly string[] ScoreItems = { "1. Ada  120", "2. Lin  95", "3. Sam  80" };

    public override void Init()
    {
        ScenePrivate.Chat.Subscribe(Chat.DefaultChannel, OnChat, true);
    }

    private void OnChat(ChatData data)
    {
        if (!data.Message.Trim().Equals("/menu", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        AgentPrivate agent = ScenePrivate.FindAgent(data.SourceId);
        if (agent == null || !agent.IsValid)
        {
            return;
        }

        ShowMain(agent.Client.UI.Menu);
    }

    // Back reports SelectedIndex -1 and SelectedItem "back". Read the selection
    // before calling Show or Hide again, because they reset it.
    private static bool IsBack(UIMenu menu)
    {
        return menu.SelectedIndex == -1 && menu.SelectedItem == "back";
    }

    // The top page has nowhere to go back to, so it uses the original overload (no Back button).
    private void ShowMain(UIMenu menu)
    {
        menu.Show("Main menu", "Pick a page", "", MainItems, 50.0f, 50.0f, true, true, (OperationCompleteEvent result) =>
        {
            if (!result.Success || menu.SelectedIndex < 0)
            {
                return; // closed, or replaced by another menu
            }

            switch (menu.SelectedItem)
            {
                case "Settings": ShowSettings(menu); break;
                case "Scoreboard": StartCoroutine(ShowScoreboard, menu); break;
                default: menu.Hide(); break;
            }
        });
    }

    // A sub-page with a Back button. Pressing Back leaves the menu open; the script
    // decides what to show next, here the previous (main) page.
    private void ShowSettings(UIMenu menu)
    {
        menu.Show("Settings", "Audio and hints", "Back returns to the main menu", SettingsItems, 50.0f, 50.0f, true, true,
                  showBackButton: true, handler: (OperationCompleteEvent result) =>
        {
            if (!result.Success)
            {
                return;
            }

            if (IsBack(menu))
            {
                ShowMain(menu);
                return;
            }

            if (menu.SelectedIndex >= 0)
            {
                Log.Write("Settings choice: " + menu.SelectedItem);
                ShowSettings(menu);
            }
        });
    }

    // A styled page driven from a coroutine. WaitFor blocks until a row or Back is clicked.
    private void ShowScoreboard(UIMenu menu)
    {
        Color panel = new Color(0.08f, 0.10f, 0.14f, 0.95f);
        Color border = new Color(0.95f, 0.75f, 0.20f, 1.0f);
        Color title = new Color(1.0f, 0.90f, 0.50f, 1.0f);
        Color text = new Color(0.90f, 0.90f, 0.90f, 1.0f);
        Color accent = new Color(0.95f, 0.75f, 0.20f, 1.0f);

        while (true)
        {
            OperationCompleteEvent result = WaitFor((Action<OperationCompleteEvent> done) =>
                menu.ShowStyled("Scoreboard", "Top players", "", ScoreItems, 50.0f, 40.0f, true, false, true,
                                panel, border, title, text, accent, done));

            if (!result.Success || menu.SelectedIndex < -1)
            {
                return; // closed
            }

            if (IsBack(menu))
            {
                ShowMain(menu);
                return;
            }

            Log.Write("Scoreboard row: " + menu.SelectedItem);
        }
    }
}
