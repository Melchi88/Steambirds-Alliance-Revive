using System.Collections.Generic;
using UnityEngine;

// The part of EntityLook that touches the unit's renderers (1.44.0): which materials a look swaps, the colour it writes and how it puts the
// stock materials back. Found in the game's own data (sharedassets1, the shaders' vertex input signatures and properties):
//  - SBA/Plane, SBA/PlaneGlossy(Tinted) and Mesh/HSVC_Lit are opaque, read the mesh's vertex colour and have no _Color. Most unit art
//    is drawn with SBA/Plane through GenericPlaneMesh. They become Sprites/Diffuse (lit, _Color x vertex colour x texture, alpha blended).
//  - SBA/PlaneTextured (the palette-textured units: 240 of the 543 art names) never reads the vertex colour, and 136 of those meshes carry
//    colours it ignores, so Sprites/Diffuse would tint them wrong. They become Legacy Shaders/Transparent/VertexLit (lit, _Color x texture,
//    ignores vertex colour).
//  - A SpriteRenderer multiplies its own colour into the vertex colour: its colour is multiplied by the look.
//  - Anything else a picture holds (glows, lines, the shield bubble, Unlit/Transparent quads) is left as the game draws it.
// Each painted renderer wears its own clone of the see-through material of its stock one (the stock texture is copied; the clones are kept
// in a pool and reused), so the colour is a plain material property: no property block of ours, and the ones the game writes (palette texture,
// hit flash, shield strength) stay as they are. A swap only exists while the look needs it.
public static partial class EntityLook
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int SpecColorId = Shader.PropertyToID("_SpecColor");

    private static readonly string[] vertexColoured = { "SBA/Plane", "SBA/PlaneGlossy", "SBA/PlaneGlossyTinted", "Mesh/HSVC_Lit" };
    private const string TexturedName = "SBA/PlaneTextured";
    private const string DiffuseName = "Sprites/Diffuse";
    private const string VertexLitName = "Legacy Shaders/Transparent/VertexLit";

    private static Shader diffuseShader, vertexLitShader;
    private static bool shadersSearched;
    private static readonly Dictionary<Material, Material> swapOf = new Dictionary<Material, Material>();       // stock material -> our template (null: not ours to swap)
    private static readonly Dictionary<Material, Material> originalOf = new Dictionary<Material, Material>();   // our template or clone -> its stock material
    private static readonly Dictionary<Material, Stack<Material>> clonePool = new Dictionary<Material, Stack<Material>>();
    private static readonly List<Material> materialList = new List<Material>(4);
    private static readonly List<Slot> slotList = new List<Slot>(16);

    // Puts the see-through materials on the renderers of the unit's picture, once per picture.
    private static void Paint(UnitScript unit, LookState s)
    {
        s.Painted = true;
        s.Slots = null;
        ArtInfo info = unit.artInfo;
        Renderer[] renderers = info != null ? info.renderers : null;
        if (renderers == null) return;
        EnsureShaders();
        slotList.Clear();
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null) continue;
            SpriteRenderer sprite = renderer as SpriteRenderer;
            if (sprite != null)
            {
                slotList.Add(new Slot { Sprite = sprite, Original = sprite.color });
                continue;
            }
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
            Slot slot = SwapMaterials(renderer);
            if (slot != null) slotList.Add(slot);
        }
        s.Slots = slotList.ToArray();
        slotList.Clear();
    }

    // Puts a clone of the see-through material on every material slot of the renderer that is the unit art's (null when none is).
    private static Slot SwapMaterials(Renderer renderer)
    {
        renderer.GetSharedMaterials(materialList);
        Material[] clones = null;
        for (int k = 0; k < materialList.Count; k++)
        {
            Material material = materialList[k];
            if (material == null) continue;
            Material stock;
            if (originalOf.TryGetValue(material, out stock)) material = stock;   // a leftover of an earlier look: start from the stock material
            Material template = SwapFor(material);
            if (template == null)
            {
                materialList[k] = material;
                continue;
            }
            if (clones == null) clones = new Material[materialList.Count];
            clones[k] = TakeClone(material, template);
            materialList[k] = clones[k];
        }
        Slot slot = null;
        if (clones != null)
        {
            renderer.sharedMaterials = materialList.ToArray();
            slot = new Slot { Mesh = renderer, Clones = clones };
        }
        materialList.Clear();
        return slot;
    }

    private static Material TakeClone(Material stock, Material template)
    {
        Stack<Material> pool;
        if (clonePool.TryGetValue(stock, out pool))
        {
            while (pool.Count > 0)
            {
                Material pooled = pool.Pop();
                if (pooled != null) return pooled;
            }
        }
        Material clone = new Material(template);
        clone.name = template.name;
        clone.hideFlags = HideFlags.HideAndDontSave;
        originalOf[clone] = stock;
        return clone;
    }

    // A clone that left its renderer is free for the next one.
    private static void ReleaseClone(Material clone, Material stock)
    {
        Stack<Material> pool;
        if (!clonePool.TryGetValue(stock, out pool))
        {
            pool = new Stack<Material>(4);
            clonePool[stock] = pool;
        }
        pool.Push(clone);
    }

    // The see-through counterpart of a stock material, or null when the material is not one of the unit art's (it stays as it is).
    private static Material SwapFor(Material original)
    {
        Material swap;
        if (swapOf.TryGetValue(original, out swap)) return swap;
        swap = null;
        Shader source = original.shader;
        string name = source != null ? source.name : "";
        Shader target = null;
        bool lit = false;
        if (name == TexturedName)
        {
            target = vertexLitShader;
            lit = true;
        }
        else if (System.Array.IndexOf(vertexColoured, name) >= 0)
        {
            target = diffuseShader;
        }
        if (target != null)
        {
            swap = new Material(target);
            swap.name = "Look of " + original.name;
            swap.hideFlags = HideFlags.HideAndDontSave;
            if (original.HasProperty(MainTexId))
            {
                Texture texture = original.GetTexture(MainTexId);
                if (texture != null) swap.SetTexture(MainTexId, texture);
                swap.SetTextureOffset(MainTexId, original.GetTextureOffset(MainTexId));
                swap.SetTextureScale(MainTexId, original.GetTextureScale(MainTexId));
            }
            // The legacy shader's own highlight is white and strong; the unit art's (SBA) is a dull grey.
            if (lit) swap.SetColor(SpecColorId, new Color(0.2f, 0.2f, 0.2f, 0f));
            swap.SetColor(ColorId, Color.white);
            originalOf[swap] = original;
        }
        swapOf[original] = swap;
        return swap;
    }

    // The two shaders ship in the game's data (sharedassets1) and are loaded as long as its materials are. Shader.Find sees what is
    // loaded; a scan of the loaded shaders is the second try. Without one the units that need it are only sized.
    private static void EnsureShaders()
    {
        if (shadersSearched) return;
        shadersSearched = true;
        diffuseShader = FindShader(DiffuseName);
        vertexLitShader = FindShader(VertexLitName);
        if (diffuseShader == null) Warn("the game's " + DiffuseName + " shader was not found: units drawn with SBA/Plane keep their own opacity and tint.");
        if (vertexLitShader == null) Warn("the game's " + VertexLitName + " shader was not found: palette-textured units keep their own opacity and tint.");
    }

    private static Shader FindShader(string name)
    {
        Shader found = Shader.Find(name);
        if (found != null && found.isSupported) return found;
        Shader[] loaded = Resources.FindObjectsOfTypeAll<Shader>();
        for (int i = 0; i < loaded.Length; i++)
        {
            Shader candidate = loaded[i];
            if (candidate != null && candidate.name == name && candidate.isSupported) return candidate;
        }
        return null;
    }

    // The colour of the look on every renderer it painted: the multiply and the opacity, both in one colour.
    private static void Write(LookState s, float red, float green, float blue, float alpha)
    {
        Slot[] slots = s.Slots;
        if (slots == null) return;
        Color tint = new Color(red, green, blue, alpha);
        for (int i = 0; i < slots.Length; i++)
        {
            Slot slot = slots[i];
            if (slot.Sprite != null)
            {
                Color own = slot.Original;
                slot.Sprite.color = new Color(own.r * red, own.g * green, own.b * blue, own.a * alpha);
            }
            else if (slot.Clones != null)
            {
                for (int k = 0; k < slot.Clones.Length; k++)
                {
                    Material clone = slot.Clones[k];
                    if (clone != null) clone.SetColor(ColorId, tint);
                }
            }
        }
    }

    // Everything back as the game made it: the stock materials, the sprites' own colours.
    private static void Restore(LookState s)
    {
        Slot[] slots = s.Slots;
        s.Painted = false;
        s.Slots = null;
        s.ShownRed = s.ShownGreen = s.ShownBlue = s.ShownAlpha = -1f;
        s.Ease.SetFlash(0f, 0f, 0f, 0f);
        if (slots == null) return;
        for (int i = 0; i < slots.Length; i++)
        {
            Slot slot = slots[i];
            if (slot.Sprite != null) slot.Sprite.color = slot.Original;
            else if (slot.Mesh != null) RestoreMaterials(slot.Mesh);
            else ReleaseOrphans(slot);
        }
    }

    // A picture from the pool wearing a material of ours: the stock one goes back (the map from ours to the stock is kept for good).
    private static void Sanitize(ArtInfo info)
    {
        if (info == null || info.renderers == null) return;
        for (int i = 0; i < info.renderers.Length; i++)
        {
            Renderer renderer = info.renderers[i];
            if (renderer != null && (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) RestoreMaterials(renderer);
        }
    }

    // The stock materials back on the renderer, and the clones it wore back to the pool.
    private static void RestoreMaterials(Renderer renderer)
    {
        renderer.GetSharedMaterials(materialList);
        bool changed = false;
        for (int k = 0; k < materialList.Count; k++)
        {
            Material material = materialList[k];
            Material stock;
            if (material == null || !originalOf.TryGetValue(material, out stock) || stock == null) continue;
            materialList[k] = stock;
            ReleaseClone(material, stock);
            changed = true;
        }
        if (changed) renderer.sharedMaterials = materialList.ToArray();
        materialList.Clear();
    }

    // The renderer of a slot is gone (destroyed with its picture): its clones are free again.
    private static void ReleaseOrphans(Slot slot)
    {
        if (slot.Clones == null) return;
        for (int k = 0; k < slot.Clones.Length; k++)
        {
            Material clone = slot.Clones[k];
            Material stock;
            if (clone != null && originalOf.TryGetValue(clone, out stock) && stock != null) ReleaseClone(clone, stock);
        }
    }
}
