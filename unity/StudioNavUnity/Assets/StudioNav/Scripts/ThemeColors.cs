using UnityEngine;

namespace StudioNav
{
    public enum NavTheme { Cyan, Neon, Gold, Minimal, Night }

    /// <summary>Colour sets for arrows, the route line, the target outline and the building ghost.</summary>
    public struct ThemeColors
    {
        public Color arrow, path, outline, model;

        public static ThemeColors For(NavTheme t)
        {
            switch (t)
            {
                case NavTheme.Neon:
                    return new ThemeColors { arrow = new Color(1f, 0.2f, 0.8f, 0.95f), path = new Color(0.6f, 0.2f, 1f, 0.55f), outline = new Color(0.2f, 1f, 0.6f, 1f), model = new Color(0.6f, 0.4f, 1f, 0.12f) };
                case NavTheme.Gold:
                    return new ThemeColors { arrow = new Color(1f, 0.78f, 0.2f, 0.95f), path = new Color(1f, 0.6f, 0.1f, 0.5f), outline = new Color(1f, 1f, 1f, 1f), model = new Color(1f, 0.9f, 0.7f, 0.1f) };
                case NavTheme.Minimal:
                    return new ThemeColors { arrow = new Color(1f, 1f, 1f, 0.95f), path = new Color(1f, 1f, 1f, 0.35f), outline = new Color(1f, 1f, 1f, 0.9f), model = new Color(1f, 1f, 1f, 0.06f) };
                case NavTheme.Night:
                    return new ThemeColors { arrow = new Color(0.3f, 1f, 0.3f, 0.95f), path = new Color(0.2f, 0.8f, 0.2f, 0.5f), outline = new Color(1f, 0.3f, 0.3f, 1f), model = new Color(0.3f, 1f, 0.3f, 0.08f) };
                default:
                    return new ThemeColors { arrow = new Color(0f, 0.9f, 1f, 0.9f), path = new Color(0f, 0.6f, 1f, 0.5f), outline = new Color(1f, 0.75f, 0f, 1f), model = new Color(1f, 1f, 1f, 0.12f) };
            }
        }
    }
}
