using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace NeckedHeartRealistic
{
    public sealed partial class NeckedHeart : BaseUnityPlugin
    {
        static BalloonDefinition variant;
        static Texture2D icon;
        static BepInEx.Logging.ManualLogSource log;
        static Action<BalloonBodyPhysics> buildRenderDetails;

        void Awake()
        {
            log = Logger;
            var harmony = new Harmony(Id);
            try {
                harmony.Patch(AccessTools.Method(typeof(BalloonSimulator), "Create3DEnvironment"),
                              prefix: Hook(nameof(Register)));
                harmony.Patch(AccessTools.Method(typeof(BalloonSimulator), "BalloonIconResource"),
                              postfix: Hook(nameof(ChooseIcon)));
                harmony.Patch(AccessTools.Method(typeof(BalloonSimulator), "CanChangeBalloonColor"),
                              postfix: Hook(nameof(AllowColor)));
                buildRenderDetails = BodyAction("BuildRenderDetails");
                PatchShape(harmony);
                harmony.Patch(AccessTools.Method(typeof(BalloonBodyPhysics), "BlendShapeTarget"),
                              prefix: Hook(nameof(Inflate)));
                harmony.Patch(AccessTools.Method(typeof(BalloonBodyPhysics), "BuildRenderSurface"),
                              postfix: Hook(nameof(SmoothSurface)));
                foreach (string method in new[] { "BuildRenderTopology", "BuildDetailWings" })
                    harmony.Patch(AccessTools.Method(typeof(BalloonBodyPhysics), method),
                                  transpiler: Hook(nameof(EnableDetail)));
                // The game handles pumping, popping and wand enchantment.
                // Geometry follows the resulting target volume in both modes.
            } catch (Exception e) {
                harmony.UnpatchSelf();
                log.LogError($"Cannot load {Label} on this build: {e}");
            }
        }

        static HarmonyMethod Hook(string method) => new HarmonyMethod(typeof(NeckedHeart), method);

        static Action<BalloonBodyPhysics> BodyAction(string name) =>
            (Action<BalloonBodyPhysics>)AccessTools.Method(typeof(BalloonBodyPhysics), name)
                .CreateDelegate(typeof(Action<BalloonBodyPhysics>));

        static bool Owns(BalloonDefinition definition) => variant && ReferenceEquals(definition, variant);

        // Keep the getter in the instruction stream. Each installed plugin
        // can then OR its own definition into this one branch, in either order.
        // Stack: receiver -> receiver, receiver -> receiver, result -> result.
        static IEnumerable<CodeInstruction> EnableDetail(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(BalloonDefinition), "HasCharacter");
            var combine = AccessTools.Method(typeof(NeckedHeart), nameof(UsesDetail));
            bool found = false;
            foreach (var instruction in instructions) {
                if (!instruction.Calls(getter)) {
                    yield return instruction;
                    continue;
                }
                found = true;
                yield return new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(instruction);
                yield return instruction;
                yield return new CodeInstruction(OpCodes.Call, combine);
            }
            if (!found) throw new MissingMethodException("Missing balloon check: " + getter.Name);
        }

        static bool UsesDetail(BalloonDefinition definition, bool original) => original || Owns(definition);

        // Insert after stock sorting, before building the body, hose and UI.
        static void Register(BalloonSimulator __instance, ref BalloonDefinition[] ___balloonTypes,
                             ref BalloonDefinition ___balloonDefinition,
                             ref int ___balloonTypeIndex, ref int ___balloonChoiceIndex,
                             Dictionary<string, Sprite> ___runtimeUISprites)
        {
            var types = new List<BalloonDefinition>(___balloonTypes);
            int heart = types.FindIndex(d => d.heart && d.name.Replace("(Clone)", "") == "Heart");
            if (heart < 0 || types.Exists(d => d.name == Label)) return;
            try {
                var original = Resources.Load<BalloonDefinition>("Balloons/Heart");
                var def = Instantiate(original ? original : types[heart]);
                def.name = def.displayName = Label;
                def.allowColorChange = true;
                int index = heart + 1;
                // Classic always inserts at heart + 1, even if it loads later.
                if (index < types.Count && types[index].name == "Necked Heart") ++index;
                def.startStrokes = 0f;
                def.maximumVolume *= .20f;
                def.maximumPumpVolumePerStroke *= .20f;
                AccessTools.Method(typeof(BalloonSimulator), "LoadBalloonLook")
                           .Invoke(__instance, new object[] {def});
                ___runtimeUISprites[IconPath] = CreateIcon();

                var field = AccessTools.Field(typeof(BalloonImagePrints), "Takers");
                var takers = new List<string>((string[])field.GetValue(null));
                if (!takers.Contains(Label)) {
                    takers.Add(Label);
                    field.SetValue(null, takers.ToArray());
                }
                types.Insert(index, def);
                variant = def;
                ___balloonTypes = types.ToArray();
                log.LogInfo($"Added {Label} after {types[index - 1].name}.");
                if (Array.IndexOf(Environment.GetCommandLineArgs(), Shortcut) >= 0) {
                    ___balloonDefinition = def;
                    ___balloonTypeIndex = ___balloonChoiceIndex = index;
                    log.LogInfo($"Selected {Label} for this launch.");
                } else {
                    if (___balloonTypeIndex >= index) ++___balloonTypeIndex;
                    if (___balloonChoiceIndex >= index) ++___balloonChoiceIndex;
                }
            } catch (Exception e) {
                log.LogError($"Could not add {Label}: {e}");
            }
        }

        static Sprite CreateIcon()
        {
            if (!icon) {
                using (var stream = typeof(NeckedHeart).Assembly.GetManifestResourceStream("necked-heart.png"))
                using (var reader = new BinaryReader(stream)) {
                    icon = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    if (!icon.LoadImage(reader.ReadBytes((int)stream.Length), true))
                        throw new InvalidDataException("Unreadable menu icon");
                    icon.wrapMode = TextureWrapMode.Clamp;
                    icon.filterMode = FilterMode.Trilinear;
                }
            }
            var sprite = Sprite.Create(icon, new Rect(0, 0, icon.width, icon.height), new Vector2(.5f, .5f),
                                       100f, 0, SpriteMeshType.FullRect);
            sprite.name = Label;
            return sprite;
        }

        static void ChooseIcon(BalloonDefinition definition, ref string __result)
        {
            if (Owns(definition)) __result = IconPath;
        }

        static void AllowColor(BalloonDefinition definition, ref bool __result)
        {
            if (Owns(definition)) __result = true;
        }
    }
}
