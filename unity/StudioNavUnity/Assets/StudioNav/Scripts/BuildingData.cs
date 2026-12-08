using System;
using UnityEngine;

namespace StudioNav
{
    // All positions are in the model's own units and axes, as you read them in Fusion:
    // centimetres, Z up. The app converts them to metres / Y up.

    /// <summary>A printed QR on a wall. One per floor (or more): scanning any of them aligns the whole building.</summary>
    [Serializable]
    public class QrAnchor
    {
        public string name = "Studio window";
        [Tooltip("Centre of the printed QR, model cm (Z up).")]
        public Vector3 centerCm = new Vector3(-10f, 275f, 125f);
        [Tooltip("Direction the QR faces (from the wall into the room), model axes.")]
        public Vector3 facingCm = new Vector3(-1f, 0f, 0f);
        [Tooltip("Width of the BLACK square on paper, in cm. Measure it with a ruler.")]
        public float printedWidthCm = 15f;
        [Tooltip("Picture of this QR (Read/Write enabled). Leave empty to use the studio QR from qr.pdf. Every anchor needs a different picture.")]
        public Texture2D image;
        [Tooltip("If you set your own image: its full width divided by the black square's width (1 if it has no white margin).")]
        public float imageWidthFactor = 1f;
    }

    [Serializable]
    public class Destination
    {
        public string name = "Door";
        [Tooltip("Other words people may type, separated by commas.")]
        public string aliases = "door, exit, out, porte, sortie";
        [Tooltip("Point on the floor where the arrows end, model cm.")]
        public Vector3 floorPointCm = new Vector3(-60f, 485f, 0f);
        [Tooltip("Optional outline drawn around the target (e.g. the door), two opposite corners in model cm. Leave both at 0 for none.")]
        public Vector3 outlineMinCm = new Vector3(-110f, 540f, 0f);
        public Vector3 outlineMaxCm = new Vector3(-10f, 540f, 200f);

        public bool Matches(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            query = query.Trim().ToLowerInvariant();
            if (name.ToLowerInvariant().Contains(query)) return true;
            foreach (var a in aliases.Split(','))
            {
                var t = a.Trim().ToLowerInvariant();
                if (t.Length > 0 && (t.Contains(query) || query.Contains(t))) return true;
            }
            return false;
        }
    }
}
