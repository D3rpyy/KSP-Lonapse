// The skin of a kerbal head, to lay the rim of the eyelids on. Eyelids fills it from the head mesh in the game. Some stock
// suits have a mesh that a mod can not read, those get the same numbers from HeadSkinData.
// Pure maths, so it can be tested and drawn without the game.
using System;

namespace Lonapse
{
    public sealed class HeadSkin
    {
        /// <summary>Per point: place and normal (3 each) in the space of the upper jaw bone, texture (2), bones and weights (4 each).</summary>
        public float[] p, n, uv, weight;
        public int[] tri, bone;
        public string[] bones;
        /// <summary>Per bone 12 numbers, three rows: from the space of the upper jaw at rest to the space of that bone.</summary>
        public float[] bind;
        public int jaw;

        static HeadSkin male, male2, female, femaleInside;

        /// <summary>The baked skin. newer is the male head of the later suits, the one with more bones. The cheeks of the women
        /// hang on the bones in another way inside a ship than outside.</summary>
        public static HeadSkin Stock(bool woman, bool newer, bool inside)
        {
            if (woman && inside) return femaleInside ?? (femaleInside = From(HeadSkinData.FemaleInside));
            if (woman) return female ?? (female = From(HeadSkinData.Female));
            if (newer) return male2 ?? (male2 = From(HeadSkinData.Male2));
            return male ?? (male = From(HeadSkinData.Male));
        }

        static HeadSkin From(HeadSkinData.Baked b)
        {
            return new HeadSkin
            {
                p = Scale(b.p, 1e-5f), n = Scale(b.n, 1e-3f), uv = Scale(b.uv, 1e-5f), weight = Scale(b.weight, 1e-3f), bind = Scale(b.bind, 1e-5f),
                tri = b.tri, bone = b.bone, bones = b.bones, jaw = 0
            };
        }

        static float[] Scale(int[] a, float s)
        {
            var r = new float[a.Length];
            for (int i = 0; i < r.Length; i++) r[i] = a[i] * s;
            return r;
        }
    }
}
