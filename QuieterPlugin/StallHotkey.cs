using System;
using BepInEx.Logging;
using HarmonyLib;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;

// 1.30.0: a key opens and closes the vendor's sale stall. The client's TradeClient has everything a stall needs (TryOpenStallAt sends
// RequestOpenStall, CloseStall sends RequestCloseStall) but the line that calls them is cut out of this build: Update() reads the key
// "System_Open_Trade_Stall" and throws the answer away (`if (false)`). This runs the same calls on a key of the plugin's own
// (BepInEx config: Fixes > SaleStallKey). The server (Social\SaleStalls.cs) decides whether the stall opens and shows the sign.
public static class StallHotkey
{
    private static ManualLogSource log;
    private static KeyCode key;
    private static readonly FieldInfo StateField = AccessTools.Field(typeof(TradeClient), "currentState");
    // The plane the stall was opened with: a stall is gone when its plane is (death, swap, another server), and the client does not say so.
    private static GameObject openedWith;

    public static void Apply(Harmony harmony, ManualLogSource logger, KeyCode stallKey)
    {
        log = logger;
        key = stallKey;
        if (stallKey == KeyCode.None) return;
        MethodInfo update = AccessTools.Method(typeof(TradeClient), "Update");
        if (update == null || StateField == null)
        {
            log.LogWarning("Sale stall key off: TradeClient.Update or its state was not found.");
            return;
        }
        try
        {
            harmony.Patch(update, prefix: new HarmonyMethod(typeof(StallHotkey), nameof(BeforeUpdate)));
            log.LogInfo("Sale stall key: " + stallKey + " (opens and closes your stall).");
        }
        catch (Exception e)
        {
            log.LogWarning("Sale stall key off: " + e.GetType().Name + " " + e.Message);
        }
    }

    // The game's own Update still runs after this (it does nothing).
    private static void BeforeUpdate(TradeClient __instance)
    {
        try
        {
            if (!Input.GetKeyDown(key) || IsTyping()) return;
            GameObject plane = UnitScript.localPlayerUnit;
            if (plane == null) return;

            // State of TradeClient: 0 Idle, 1 OpeningStall (waiting for the server), 2 Vending.
            int state = Convert.ToInt32(StateField.GetValue(__instance));
            if (state == 2 && openedWith != plane)
            {
                state = 0;
                StateField.SetValue(__instance, Enum.ToObject(StateField.FieldType, 0));
            }

            if (state == 0)
            {
                openedWith = plane;
                __instance.TryOpenStallAt(plane.transform.position);
            }
            else if (state == 2)
            {
                __instance.CloseStall();
            }
        }
        catch (Exception e)
        {
            log.LogWarning("Sale stall key: " + e.GetType().Name + " " + e.Message);
        }
    }

    // A text field has the focus (the chat, a popup): the key is a letter for it.
    private static bool IsTyping()
    {
        EventSystem system = EventSystem.current;
        GameObject selected = system != null ? system.currentSelectedGameObject : null;
        if (selected == null) return false;
        foreach (Component component in selected.GetComponents<Component>())
            if (component != null && component.GetType().Name.IndexOf("InputField", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }
}
