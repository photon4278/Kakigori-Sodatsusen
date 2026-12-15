using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kagemichi.Sundae
{
    public enum Flavor { Strawberry = 0, Mango = 1, Matcha = 2, Grape = 3, Milk = 4 }

    /// <summary>Procedural placeholder models (primitives, no colliders, no shadows).</summary>
    public static class SundaeArt
    {
        static SundaePalette P => SundaePalette.Instance;

        public static Material Snow => SundaePalette.Get(P ? P.snow : null, "snow", new Color(0.96f, 0.98f, 1f));
        public static Material Scarf => SundaePalette.Get(P ? P.scarf : null, "scarf", new Color(0.2f, 0.55f, 0.85f));
        public static Material Bag => SundaePalette.Get(P ? P.bag : null, "bag", new Color(0.55f, 0.35f, 0.2f));
        public static Material BowlBlue => SundaePalette.Get(P ? P.bowlBlue : null, "bowlBlue", new Color(0.18f, 0.42f, 0.86f));
        public static Material CloudIce => SundaePalette.Get(P ? P.cloudIce : null, "cloudIce", new Color(0.93f, 0.97f, 1f));
        public static Material CloudPattern => SundaePalette.Get(P ? P.cloudPattern : null, "cloudPattern", Color.white, true);
        public static Material Spoon => SundaePalette.Get(P ? P.spoonMetal : null, "spoon", new Color(0.82f, 0.84f, 0.88f));
        public static Material BotSkin => SundaePalette.Get(P ? P.botSkin : null, "botSkin", new Color(0.78f, 0.8f, 0.84f));
        public static Material Bean => SundaePalette.Get(P ? P.bean : null, "bean", new Color(0.42f, 0.12f, 0.1f));
        public static Material Mirror => SundaePalette.Get(P ? P.mirror : null, "mirror", new Color(0.85f, 0.95f, 1f));
        public static Material LighterRed => SundaePalette.Get(P ? P.lighterRed : null, "lighterRed", new Color(0.92f, 0.2f, 0.2f));
        public static Material LighterCap => SundaePalette.Get(P ? P.lighterCap : null, "lighterCap", new Color(1f, 0.82f, 0.2f));
        public static Material AwningCloth => SundaePalette.Get(P ? P.awningCloth : null, "awning", new Color(0.1f, 0.62f, 0.6f));
        public static Material PreviewOk => SundaePalette.Get(P ? P.previewOk : null, "previewOk", new Color(0.4f, 1f, 0.8f), true);
        public static Material PreviewBad => SundaePalette.Get(P ? P.previewBad : null, "previewBad", new Color(1f, 0.35f, 0.3f), true);
        public static Material Beam => SundaePalette.Get(P ? P.beam : null, "beam", new Color(1f, 0.95f, 0.6f), true);
        public static Material Flame => SundaePalette.Get(P ? P.flame : null, "flame", new Color(1f, 0.55f, 0.15f), true);
        public static Material Line => SundaePalette.Get(P ? P.line : null, "line", Color.white, true);

        public static Material FlavorMat(Flavor f)
        {
            switch (f)
            {
                case Flavor.Strawberry: return SundaePalette.Get(P ? P.strawberry : null, "strawberry", new Color(0.93f, 0.25f, 0.35f));
                case Flavor.Mango: return SundaePalette.Get(P ? P.mango : null, "mango", new Color(1f, 0.66f, 0.12f));
                case Flavor.Matcha: return SundaePalette.Get(P ? P.matcha : null, "matcha", new Color(0.42f, 0.66f, 0.25f));
                case Flavor.Grape: return SundaePalette.Get(P ? P.grape : null, "grape", new Color(0.5f, 0.25f, 0.7f));
                default: return SundaePalette.Get(P ? P.milk : null, "milk", new Color(0.98f, 0.95f, 0.86f));
            }
        }

        public static string FlavorName(Flavor f)
        {
            switch (f)
            {
                case Flavor.Strawberry: return Loc.T("딸기", "いちご");
                case Flavor.Mango: return Loc.T("망고", "マンゴー");
                case Flavor.Matcha: return Loc.T("녹차", "抹茶");
                case Flavor.Grape: return Loc.T("포도", "ぶどう");
                default: return Loc.T("우유", "ミルク");
            }
        }

        public static Color FlavorColor(Flavor f)
        {
            Material m = FlavorMat(f);
            return m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
        }

        public static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale,
            Material mat, Quaternion? localRot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
            return go;
        }

        /// <summary>설이: a small snow delivery girl. Origin at the feet, +Y up, +Z forward.</summary>
        public static Transform BuildPlayer(Transform parent)
        {
            var root = new GameObject("Seol_Figure").transform;
            root.SetParent(parent, false);
            Part(PrimitiveType.Capsule, "Body", root, new Vector3(0, 0.55f, 0), new Vector3(0.5f, 0.5f, 0.42f), Snow);
            Part(PrimitiveType.Sphere, "Head", root, new Vector3(0, 1.18f, 0), Vector3.one * 0.44f, Snow);
            Part(PrimitiveType.Cylinder, "Scarf", root, new Vector3(0, 0.96f, 0), new Vector3(0.46f, 0.05f, 0.46f), Scarf);
            Part(PrimitiveType.Cube, "ScarfTail", root, new Vector3(0.12f, 0.82f, -0.2f), new Vector3(0.1f, 0.28f, 0.04f), Scarf);
            Part(PrimitiveType.Cube, "Bag", root, new Vector3(-0.26f, 0.6f, -0.05f), new Vector3(0.14f, 0.3f, 0.34f), Bag);
            Part(PrimitiveType.Sphere, "EyeL", root, new Vector3(-0.08f, 1.22f, 0.2f), Vector3.one * 0.05f, Bag);
            Part(PrimitiveType.Sphere, "EyeR", root, new Vector3(0.08f, 1.22f, 0.2f), Vector3.one * 0.05f, Bag);
            var hand = new GameObject("Hand").transform;
            hand.SetParent(root, false);
            hand.localPosition = new Vector3(0.3f, 0.8f, 0.2f);
            return root;
        }

        /// <summary>A hand mirror (held or as a pickup).</summary>
        public static Transform BuildMirror(Transform parent)
        {
            var root = new GameObject("Mirror").transform;
            root.SetParent(parent, false);
            Part(PrimitiveType.Cylinder, "Glass", root, new Vector3(0, 0.18f, 0), new Vector3(0.26f, 0.015f, 0.26f), Mirror, Quaternion.Euler(90, 0, 0));
            Part(PrimitiveType.Cylinder, "Rim", root, new Vector3(0, 0.18f, -0.012f), new Vector3(0.3f, 0.01f, 0.3f), LighterCap, Quaternion.Euler(90, 0, 0));
            Part(PrimitiveType.Cube, "Handle", root, new Vector3(0, 0.0f, 0), new Vector3(0.05f, 0.2f, 0.04f), Bag);
            return root;
        }

        public static Transform BuildLighter(Transform parent)
        {
            var root = new GameObject("Lighter").transform;
            root.SetParent(parent, false);
            Part(PrimitiveType.Cube, "Body", root, new Vector3(0, 0.12f, 0), new Vector3(0.16f, 0.24f, 0.08f), LighterRed);
            Part(PrimitiveType.Cube, "Cap", root, new Vector3(0, 0.27f, 0), new Vector3(0.17f, 0.07f, 0.09f), LighterCap);
            Part(PrimitiveType.Sphere, "Flame", root, new Vector3(0, 0.36f, 0), new Vector3(0.08f, 0.14f, 0.08f), Flame);
            return root;
        }

        public static Transform BuildAwningRoll(Transform parent)
        {
            var root = new GameObject("AwningRoll").transform;
            root.SetParent(parent, false);
            Part(PrimitiveType.Cylinder, "Roll", root, new Vector3(0, 0.1f, 0), new Vector3(0.18f, 0.35f, 0.18f), AwningCloth, Quaternion.Euler(0, 0, 90));
            Part(PrimitiveType.Cube, "Strap", root, new Vector3(0, 0.1f, 0), new Vector3(0.06f, 0.2f, 0.2f), Bag);
            return root;
        }

        public static Transform BuildSpoon(Transform parent, float scale = 1f)
        {
            var root = new GameObject("Spoon").transform;
            root.SetParent(parent, false);
            Part(PrimitiveType.Cylinder, "Handle", root, new Vector3(0, 0.25f, 0) * scale, new Vector3(0.05f, 0.25f, 0.05f) * scale, Spoon);
            Part(PrimitiveType.Sphere, "Bowl", root, new Vector3(0, 0.56f, 0) * scale, new Vector3(0.18f, 0.24f, 0.07f) * scale, Spoon);
            return root;
        }

        /// <summary>The cloud bowl: blue bowl with a cloud pattern and a dome of white cloud ice. +Y = surface normal.</summary>
        public static Transform BuildCloudBowl(Transform parent, out Transform ice)
        {
            var root = new GameObject("CloudBowl_Model").transform;
            root.SetParent(parent, false);
            Part(PrimitiveType.Cylinder, "Foot", root, new Vector3(0, 0.03f, 0), new Vector3(0.26f, 0.03f, 0.26f), BowlBlue);
            Part(PrimitiveType.Sphere, "Bowl", root, new Vector3(0, 0.17f, 0), new Vector3(0.62f, 0.32f, 0.62f), BowlBlue);
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f;
                Vector3 p = new Vector3(Mathf.Cos(a) * 0.3f, 0.16f, Mathf.Sin(a) * 0.3f);
                Part(PrimitiveType.Sphere, "Cloud" + i, root, p, new Vector3(0.11f, 0.07f, 0.11f), CloudPattern);
                Part(PrimitiveType.Sphere, "Cloud" + i + "b", root, p + new Vector3(Mathf.Cos(a + 0.5f) * 0.05f, 0.02f, Mathf.Sin(a + 0.5f) * 0.05f),
                    new Vector3(0.08f, 0.06f, 0.08f), CloudPattern);
            }
            var iceRoot = new GameObject("Ice").transform;
            iceRoot.SetParent(root, false);
            iceRoot.localPosition = new Vector3(0, 0.28f, 0);
            Part(PrimitiveType.Sphere, "Dome", iceRoot, new Vector3(0, 0.08f, 0), new Vector3(0.56f, 0.42f, 0.56f), CloudIce);
            Part(PrimitiveType.Sphere, "Puff", iceRoot, new Vector3(0.08f, 0.26f, 0.02f), new Vector3(0.26f, 0.2f, 0.26f), CloudIce);
            ice = iceRoot;
            return root;
        }

        /// <summary>
        /// A spoon-person of the 한입만 오총사: humanoid body, fruit shaved ice on the head, a spoon in hand.
        /// Returns the root; outputs the head-sundae root (scaled by health) and the spoon arm.
        /// </summary>
        public static Transform BuildBot(Transform parent, Flavor flavor, out Transform sundae, out Transform spoonArm)
        {
            Material fruit = FlavorMat(flavor);
            var root = new GameObject($"Bot_{flavor}_Figure").transform;
            root.SetParent(parent, false);
            Material skin = BotSkin;
            Part(PrimitiveType.Capsule, "LegL", root, new Vector3(-0.12f, 0.35f, 0), new Vector3(0.16f, 0.35f, 0.16f), skin);
            Part(PrimitiveType.Capsule, "LegR", root, new Vector3(0.12f, 0.35f, 0), new Vector3(0.16f, 0.35f, 0.16f), skin);
            Part(PrimitiveType.Capsule, "Torso", root, new Vector3(0, 0.95f, 0), new Vector3(0.44f, 0.36f, 0.3f), skin);
            Part(PrimitiveType.Capsule, "ArmL", root, new Vector3(-0.3f, 0.98f, 0), new Vector3(0.12f, 0.3f, 0.12f), skin, Quaternion.Euler(0, 0, -12));
            Part(PrimitiveType.Sphere, "Head", root, new Vector3(0, 1.42f, 0), Vector3.one * 0.32f, skin);
            Part(PrimitiveType.Cube, "Mouth", root, new Vector3(0, 1.38f, 0.155f), new Vector3(0.12f, 0.03f, 0.02f), Bean);

            var arm = new GameObject("SpoonArm").transform;
            arm.SetParent(root, false);
            arm.localPosition = new Vector3(0.3f, 1.15f, 0f);
            Part(PrimitiveType.Capsule, "ArmR", arm, new Vector3(0, -0.2f, 0), new Vector3(0.12f, 0.25f, 0.12f), skin);
            Transform spoon = BuildSpoon(arm, 0.9f);
            spoon.localPosition = new Vector3(0, -0.45f, 0.05f);
            spoon.localRotation = Quaternion.Euler(-70, 0, 0);
            spoonArm = arm;

            var hat = new GameObject("HeadSundae").transform;
            hat.SetParent(root, false);
            hat.localPosition = new Vector3(0, 1.56f, 0);
            Part(PrimitiveType.Cylinder, "Cup", hat, new Vector3(0, 0.06f, 0), new Vector3(0.42f, 0.07f, 0.42f), CloudIce);
            Part(PrimitiveType.Sphere, "Ice", hat, new Vector3(0, 0.22f, 0), new Vector3(0.5f, 0.42f, 0.5f), fruit);
            switch (flavor)
            {
                case Flavor.Strawberry:
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i / 5f * Mathf.PI * 2f;
                        Part(PrimitiveType.Capsule, "Berry" + i, hat, new Vector3(Mathf.Cos(a) * 0.16f, 0.38f, Mathf.Sin(a) * 0.16f),
                            new Vector3(0.1f, 0.08f, 0.1f), fruit, Quaternion.Euler(30, a * Mathf.Rad2Deg, 0));
                    }
                    Part(PrimitiveType.Sphere, "Top", hat, new Vector3(0, 0.5f, 0), new Vector3(0.14f, 0.18f, 0.14f), fruit);
                    break;
                case Flavor.Mango:
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i / 6f * Mathf.PI * 2f;
                        Part(PrimitiveType.Cube, "Cube" + i, hat, new Vector3(Mathf.Cos(a) * 0.15f, 0.42f, Mathf.Sin(a) * 0.15f),
                            Vector3.one * 0.1f, fruit, Quaternion.Euler(20, a * 57f, 10));
                    }
                    Part(PrimitiveType.Cube, "Top", hat, new Vector3(0, 0.5f, 0), Vector3.one * 0.13f, fruit, Quaternion.Euler(45, 45, 0));
                    break;
                case Flavor.Matcha:
                    Part(PrimitiveType.Sphere, "Scoop", hat, new Vector3(0, 0.45f, 0), new Vector3(0.24f, 0.2f, 0.24f), fruit);
                    Part(PrimitiveType.Sphere, "Bean1", hat, new Vector3(0.1f, 0.4f, 0.12f), Vector3.one * 0.07f, Bean);
                    Part(PrimitiveType.Sphere, "Bean2", hat, new Vector3(-0.12f, 0.4f, 0.06f), Vector3.one * 0.07f, Bean);
                    Part(PrimitiveType.Cube, "Leaf", hat, new Vector3(0, 0.58f, 0), new Vector3(0.05f, 0.16f, 0.1f), fruit, Quaternion.Euler(0, 0, 25));
                    break;
                case Flavor.Grape:
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i / 7f * Mathf.PI * 2f;
                        float y = 0.4f + (i % 2) * 0.08f;
                        Part(PrimitiveType.Sphere, "Grape" + i, hat, new Vector3(Mathf.Cos(a) * 0.13f, y, Mathf.Sin(a) * 0.13f), Vector3.one * 0.11f, fruit);
                    }
                    Part(PrimitiveType.Sphere, "Grape7", hat, new Vector3(0, 0.56f, 0), Vector3.one * 0.12f, fruit);
                    break;
                default:
                    Part(PrimitiveType.Sphere, "Cream", hat, new Vector3(0, 0.44f, 0), new Vector3(0.3f, 0.22f, 0.3f), fruit);
                    Part(PrimitiveType.Cylinder, "Drizzle", hat, new Vector3(0, 0.52f, 0), new Vector3(0.22f, 0.012f, 0.22f), LighterCap);
                    Part(PrimitiveType.Sphere, "Cherry", hat, new Vector3(0, 0.6f, 0), Vector3.one * 0.09f, FlavorMat(Flavor.Strawberry));
                    break;
            }
            sundae = hat;
            return root;
        }
    }
}
