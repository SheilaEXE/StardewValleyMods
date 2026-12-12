using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace FashionSenseWardrobeManager;

/// <summary>Keeps the saved, recolored body sprite for the title screen's separate farmers.</summary>
internal sealed class SaveSelectionAppearance
{
    private static SaveSelectionAppearance? _instance;
    [ThreadStatic] private static LoadGameMenu.SaveFileSlot? _drawingSlot;
    private readonly IModHelper _helper;
    private readonly IMonitor _monitor;
    private readonly ConditionalWeakTable<LoadGameMenu.SaveFileSlot, PreviewState> _previews = new();
    private static readonly FieldInfo BaseTexture = AccessTools.Field(typeof(FarmerRenderer), "baseTexture");
    private static readonly MethodInfo Recolor = AccessTools.Method(typeof(FarmerRenderer), "executeRecolorActions");

    public SaveSelectionAppearance(IModHelper helper, IMonitor monitor)
    {
        _helper = helper;
        _monitor = monitor;
        _instance = this;
        Harmony harmony = new(helper.ModRegistry.ModID + ".SaveSelection");
        harmony.Patch(AccessTools.Method(typeof(LoadGameMenu.SaveFileSlot), "drawSlotFarmer"),
            prefix: new HarmonyMethod(typeof(SaveSelectionAppearance), nameof(BeginSlot)),
            finalizer: new HarmonyMethod(typeof(SaveSelectionAppearance), nameof(EndSlot)));
        harmony.Patch(Recolor,
            prefix: new HarmonyMethod(typeof(SaveSelectionAppearance), nameof(BeforeRecolor)),
            postfix: new HarmonyMethod(typeof(SaveSelectionAppearance), nameof(AfterRecolor)));
    }

    public void CaptureSavedAppearance(string? bodyPackId)
    {
        if (bodyPackId is null || string.IsNullOrEmpty(Constants.SaveFolderName))
            return;
        try
        {
            Farmer farmer = Game1.player;
            // Fashion Sense can keep a renderer initialized before the CP layers
            // were refreshed. Rebuild from the current patched farmer asset first.
            farmer.FarmerRenderer.MarkSpriteDirty();
            Recolor.Invoke(farmer.FarmerRenderer, new object[] { farmer });
            if (BaseTexture.GetValue(farmer.FarmerRenderer) is not Texture2D texture)
                return;
            using MemoryStream stream = new();
            texture.SaveAsPng(stream, texture.Width, texture.Height);
            _helper.Data.WriteGlobalData(Key(Constants.SaveFolderName, farmer.UniqueMultiplayerID), new SavedBody
            {
                BodyPackId = bodyPackId,
                IsMale = farmer.IsMale,
                Png = Convert.ToBase64String(stream.ToArray())
            });
        }
        catch (Exception ex)
        {
            _monitor.Log($"Could not store save-selection body appearance: {ex}", LogLevel.Warn);
        }
    }

    private static string Key(string slot, long playerId) => $"save-selection-body-{slot}-{playerId}";

    private static void BeginSlot(LoadGameMenu.SaveFileSlot __instance, out LoadGameMenu.SaveFileSlot? __state)
    {
        __state = _drawingSlot;
        _drawingSlot = Context.IsWorldReady ? null : __instance;
        if (_drawingSlot is not null && _instance is not null)
        {
            try
            {
                // Fashion Sense calls a reverse-patched copy of recoloring and
                // skips our postfix. Prepare the slot before its draw prefix runs.
                Farmer farmer = _drawingSlot.Farmer;
                Recolor.Invoke(farmer.FarmerRenderer, new object[] { farmer });
                if (BaseTexture.GetValue(farmer.FarmerRenderer) is Texture2D texture)
                    _instance.Apply(_drawingSlot, texture, recolored: false);
            }
            catch (Exception ex)
            {
                _instance._monitor.Log($"Could not prepare save-selection body appearance: {ex}", LogLevel.Warn);
            }
        }
    }

    private static void EndSlot(LoadGameMenu.SaveFileSlot? __state) => _drawingSlot = __state;

    private static void BeforeRecolor(bool ____spriteDirty, out bool __state) => __state = ____spriteDirty;

    private static void AfterRecolor(Farmer farmer, Texture2D ___baseTexture, bool __state)
    {
        if (_instance is null || _drawingSlot is null || !ReferenceEquals(_drawingSlot.Farmer, farmer))
            return;
        _instance.Apply(_drawingSlot, ___baseTexture, __state);
    }

    private void Apply(LoadGameMenu.SaveFileSlot slot, Texture2D texture, bool recolored)
    {
        PreviewState state = _previews.GetValue(slot, _ => new PreviewState());
        try
        {
            if (!state.Loaded)
            {
                state.Loaded = true;
                SavedBody? body = _helper.Data.ReadGlobalData<SavedBody>(Key(slot.Farmer.slotName, slot.Farmer.UniqueMultiplayerID));
                if (body is null || body.IsMale != slot.Farmer.IsMale || !_helper.ModRegistry.IsLoaded(body.BodyPackId))
                    return;
                using MemoryStream stream = new(Convert.FromBase64String(body.Png));
                using Texture2D saved = Texture2D.FromStream(Game1.graphics.GraphicsDevice, stream);
                state.Width = saved.Width;
                state.Height = saved.Height;
                state.Pixels = new Color[saved.Width * saved.Height];
                saved.GetData(state.Pixels);
            }
            if (state.Pixels is null || texture is null || texture.IsDisposed
                || texture.Width != state.Width || texture.Height != state.Height)
                return;
            if (!ReferenceEquals(state.AppliedTexture, texture) || recolored)
            {
                texture.SetData(state.Pixels);
                state.AppliedTexture = texture;
            }
        }
        catch (Exception ex)
        {
            state.Pixels = null;
            _monitor.Log($"Could not show saved body appearance for '{slot.Farmer.slotName}': {ex}", LogLevel.Warn);
        }
    }

    private sealed class PreviewState
    {
        public bool Loaded;
        public int Width;
        public int Height;
        public Color[]? Pixels;
        public Texture2D? AppliedTexture;
    }
}

internal sealed class SavedBody
{
    public string BodyPackId { get; set; } = string.Empty;
    public bool IsMale { get; set; }
    public string Png { get; set; } = string.Empty;
}
