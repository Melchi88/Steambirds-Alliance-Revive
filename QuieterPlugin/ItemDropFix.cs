using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Inventory;
using UnityEngine;
using UnityEngine.EventSystems;

// 1.25.0: the older depots dropped a cargo item into the world (InventoryInput.DropItemInCargoSlot,
// GameServer.ItemDestination.Drop). Build 201219.1413 still has that method, and the inventory still shows
// the world drop zone, but nothing calls it: right-click, the eight cargo drop buttons and releasing a drag
// on the zone were removed. The inventory menu entry that is still named "drop" recycles (Trash) and stays that way.
// The server already turns a Drop into a loot bag the other players in the room can pick up.
public static class ItemDropFix
{
    private static ManualLogSource log;
    private static FieldInfo playerInputField;
    private static MethodInfo getButtonDown;
    private static bool dropThisDrag;
    private static bool warned;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        Patch(harmony, AccessTools.Method(typeof(InventoryDisplay), "OnCoreClick"), null, nameof(AfterClick));
        Patch(harmony, AccessTools.Method(typeof(InventoryDisplay), "OnCoreEndDrag"), nameof(BeforeEndDrag), nameof(AfterEndDrag));

        playerInputField = AccessTools.Field(typeof(InventoryInput), "playerInput");
        if (playerInputField != null)
            getButtonDown = playerInputField.FieldType.GetMethod("GetButtonDown", new[] { typeof(int) });
        if (getButtonDown != null)
            Patch(harmony, AccessTools.Method(typeof(InventoryInput), "Update"), null, nameof(AfterInventoryInput));
        else
            logger.LogWarning("Cargo drop buttons off: InventoryInput.playerInput.GetButtonDown was not found.");

        logger.LogInfo("Cargo world drop on (right-click, drag onto the world, cargo drop buttons).");
    }

    private static void Patch(Harmony harmony, MethodInfo target, string prefix, string postfix)
    {
        string name = prefix ?? postfix;
        if (target == null)
        {
            log.LogWarning("Cargo world drop " + name + " off: method not found.");
            return;
        }
        try
        {
            harmony.Patch(target,
                prefix: prefix != null ? new HarmonyMethod(typeof(ItemDropFix), prefix) : null,
                postfix: postfix != null ? new HarmonyMethod(typeof(ItemDropFix), postfix) : null);
        }
        catch (Exception e)
        {
            log.LogWarning("Cargo world drop " + name + " off: " + e.GetType().Name + " " + e.Message);
        }
    }

    // Right-click on a cargo slot (UICoreClickType.Alternate). The current client ignores that click.
    private static void AfterClick(UICoreControl obj, UICoreClickType clickType)
    {
        if (clickType != UICoreClickType.Alternate) return;
        TryDrop(obj);
    }

    // Record the zone before OnCoreEndDrag hides it. The older method compared pointerEnter to InWorldDropZone
    // after hiding it; reading it first keeps the check if hiding the zone clears the pointer.
    private static void BeforeEndDrag(InventoryDisplay __instance, PointerEventData eventData)
    {
        dropThisDrag = __instance != null && OverDropZone(__instance.InWorldDropZone, eventData);
    }

    private static void AfterEndDrag(UICoreControl obj)
    {
        bool drop = dropThisDrag;
        dropThisDrag = false;
        if (drop) TryDrop(obj);
    }

    // Rewired actions 25-32, one per cargo slot. The current Update only reads the equip buttons.
    private static void AfterInventoryInput(InventoryInput __instance)
    {
        try
        {
            object player = playerInputField.GetValue(__instance);
            if (player == null) return;
            int[] ids = InventoryInput.cargoButtonInputDropIds;
            for (int i = 0; i < ids.Length; i++)
            {
                if ((bool)getButtonDown.Invoke(player, new object[] { ids[i] }))
                    __instance.DropItemInCargoSlot(i);
            }
        }
        catch (Exception e)
        {
            WarnOnce(e);
        }
    }

    // InventoryDisplay.DropCargoItem, which this client still has and never calls.
    private static void TryDrop(UICoreControl obj)
    {
        try
        {
            if (obj == null) return;
            UGUIBase button = obj.GetComponent<UGUIBase>();
            if (button == null) return;
            Tuple<int, InventoryLocation> slot = InventoryDisplay.ButtonIdxToArrayIdx(button.Index);
            if (slot.Item2 != InventoryLocation.Cargo) return;
            PlayerHud hud = PlayerHud.Instance;
            if (hud == null || hud.invInput == null) return;
            hud.invInput.DropItemInCargoSlot(slot.Item1);
        }
        catch (Exception e)
        {
            WarnOnce(e);
        }
    }

    private static bool OverDropZone(GameObject zone, PointerEventData eventData)
    {
        if (zone == null || eventData == null || eventData.pointerEnter == null) return false;
        Transform entered = eventData.pointerEnter.transform;
        while (entered != null)
        {
            if (entered.gameObject == zone) return true;
            entered = entered.parent;
        }
        return false;
    }

    private static void WarnOnce(Exception e)
    {
        if (warned) return;
        warned = true;
        log.LogWarning("Cargo world drop failed: " + e.GetType().Name + " " + e.Message);
    }
}
