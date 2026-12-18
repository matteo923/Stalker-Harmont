using UnityEngine;

namespace Harmont.Places
{
    /// <summary>
    /// Police à un trait pour tubes néon : capitales A-Z, chiffres, - . ' ! et espace.
    /// Chaque glyphe est une liste de traits (lignes brisées) sur une grille de 4 de large et 6 de haut,
    /// origine en bas à gauche ; coins chanfreinés à la façon des lettres de néon soviétiques.
    /// Un trait dont le dernier point égale le premier est fermé. Aucune donnée statique : chaque appel
    /// crée ses tableaux (appelé seulement quand le texte change).
    /// </summary>
    public static class NeonStrokeFont
    {
        public const float CellWidth = 4f;
        public const float CellHeight = 6f;

        static Vector2 P(float x, float y) => new Vector2(x, y);

        /// <summary>Traits du caractère (minuscules converties) ; faux si le caractère n'existe pas.</summary>
        public static bool TryGetGlyph(char c, out Vector2[][] strokes, out float width)
        {
            width = CellWidth;
            strokes = char.ToUpperInvariant(c) switch
            {
                ' ' => new Vector2[0][],
                'A' => new[] { new[] { P(0, 0), P(0, 5), P(1, 6), P(3, 6), P(4, 5), P(4, 0) }, new[] { P(0, 3), P(4, 3) } },
                'B' => new[] { new[] { P(0, 0), P(0, 6), P(3, 6), P(4, 5), P(4, 4), P(3, 3), P(0, 3) },
                               new[] { P(3, 3), P(4, 2), P(4, 1), P(3, 0), P(0, 0) } },
                'C' => new[] { new[] { P(4, 5), P(3, 6), P(1, 6), P(0, 5), P(0, 1), P(1, 0), P(3, 0), P(4, 1) } },
                'D' => new[] { new[] { P(0, 0), P(0, 6), P(2.5f, 6), P(4, 4.5f), P(4, 1.5f), P(2.5f, 0), P(0, 0) } },
                'E' => new[] { new[] { P(4, 6), P(0, 6), P(0, 0), P(4, 0) }, new[] { P(0, 3), P(3, 3) } },
                'F' => new[] { new[] { P(4, 6), P(0, 6), P(0, 0) }, new[] { P(0, 3), P(3, 3) } },
                'G' => new[] { new[] { P(4, 5), P(3, 6), P(1, 6), P(0, 5), P(0, 1), P(1, 0), P(3, 0), P(4, 1), P(4, 3), P(2, 3) } },
                'H' => new[] { new[] { P(0, 0), P(0, 6) }, new[] { P(4, 0), P(4, 6) }, new[] { P(0, 3), P(4, 3) } },
                'I' => new[] { new[] { P(1, 6), P(3, 6) }, new[] { P(2, 6), P(2, 0) }, new[] { P(1, 0), P(3, 0) } },
                'J' => new[] { new[] { P(1, 6), P(4, 6) }, new[] { P(3, 6), P(3, 1), P(2, 0), P(1, 0), P(0, 1) } },
                'K' => new[] { new[] { P(0, 0), P(0, 6) }, new[] { P(4, 6), P(0, 2.5f) }, new[] { P(1.3f, 3.64f), P(4, 0) } },
                'L' => new[] { new[] { P(0, 6), P(0, 0), P(4, 0) } },
                'M' => new[] { new[] { P(0, 0), P(0, 6), P(2, 3), P(4, 6), P(4, 0) } },
                'N' => new[] { new[] { P(0, 0), P(0, 6), P(4, 0), P(4, 6) } },
                'O' => new[] { Ring() },
                'P' => new[] { new[] { P(0, 0), P(0, 6), P(3, 6), P(4, 5), P(4, 4), P(3, 3), P(0, 3) } },
                'Q' => new[] { Ring(), new[] { P(2.5f, 1.5f), P(4.3f, -0.3f) } },
                'R' => new[] { new[] { P(0, 0), P(0, 6), P(3, 6), P(4, 5), P(4, 4), P(3, 3), P(0, 3) }, new[] { P(2, 3), P(4, 0) } },
                'S' => new[] { new[] { P(4, 5), P(3, 6), P(1, 6), P(0, 5), P(0, 4), P(1, 3), P(3, 3), P(4, 2), P(4, 1), P(3, 0), P(1, 0), P(0, 1) } },
                'T' => new[] { new[] { P(0, 6), P(4, 6) }, new[] { P(2, 6), P(2, 0) } },
                'U' => new[] { new[] { P(0, 6), P(0, 1), P(1, 0), P(3, 0), P(4, 1), P(4, 6) } },
                'V' => new[] { new[] { P(0, 6), P(2, 0), P(4, 6) } },
                'W' => new[] { new[] { P(0, 6), P(1, 0), P(2, 3), P(3, 0), P(4, 6) } },
                'X' => new[] { new[] { P(0, 6), P(4, 0) }, new[] { P(0, 0), P(4, 6) } },
                'Y' => new[] { new[] { P(0, 6), P(2, 3), P(4, 6) }, new[] { P(2, 3), P(2, 0) } },
                'Z' => new[] { new[] { P(0, 6), P(4, 6), P(0, 0), P(4, 0) } },
                '0' => new[] { Ring(), new[] { P(0.6f, 1.2f), P(3.4f, 4.8f) } },
                '1' => new[] { new[] { P(1, 5), P(2, 6), P(2, 0) }, new[] { P(1, 0), P(3, 0) } },
                '2' => new[] { new[] { P(0, 5), P(1, 6), P(3, 6), P(4, 5), P(4, 4), P(0, 0), P(4, 0) } },
                '3' => new[] { new[] { P(0, 5), P(1, 6), P(3, 6), P(4, 5), P(4, 4), P(3, 3), P(4, 2), P(4, 1), P(3, 0), P(1, 0), P(0, 1) },
                               new[] { P(1.5f, 3), P(3, 3) } },
                '4' => new[] { new[] { P(3, 0), P(3, 6), P(0, 2), P(4, 2) } },
                '5' => new[] { new[] { P(4, 6), P(0, 6), P(0, 3.5f), P(3, 3.5f), P(4, 2.5f), P(4, 1), P(3, 0), P(1, 0), P(0, 1) } },
                '6' => new[] { new[] { P(4, 5), P(3, 6), P(1, 6), P(0, 5), P(0, 1), P(1, 0), P(3, 0), P(4, 1), P(4, 2.5f), P(3, 3.5f), P(0, 3.5f) } },
                '7' => new[] { new[] { P(0, 6), P(4, 6), P(1.5f, 0) } },
                '8' => new[] { new[] { P(1, 3), P(0, 4), P(0, 5), P(1, 6), P(3, 6), P(4, 5), P(4, 4), P(3, 3), P(1, 3),
                                       P(0, 2), P(0, 1), P(1, 0), P(3, 0), P(4, 1), P(4, 2), P(3, 3) } },
                '9' => new[] { new[] { P(0, 1), P(1, 0), P(3, 0), P(4, 1), P(4, 5), P(3, 6), P(1, 6), P(0, 5), P(0, 3.5f), P(1, 2.5f), P(4, 2.5f) } },
                '-' => new[] { new[] { P(0.5f, 3), P(3.5f, 3) } },
                '.' => new[] { new[] { P(0, 0), P(0.4f, 0) } },
                '\'' => new[] { new[] { P(0, 6), P(0, 4.5f) } },
                '!' => new[] { new[] { P(0, 6), P(0, 1.6f) }, new[] { P(0, 0.4f), P(0, 0) } },
                _ => null,
            };

            if (c == '.' || c == '\'' || c == '!') width = 0.4f;
            else if (c == ' ') width = 2.5f;
            return strokes != null;
        }

        static Vector2[] Ring() => new[]
        {
            P(1, 0), P(0, 1), P(0, 5), P(1, 6), P(3, 6), P(4, 5), P(4, 1), P(3, 0), P(1, 0),
        };
    }
}
