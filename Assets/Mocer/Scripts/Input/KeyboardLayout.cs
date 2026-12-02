using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace Mocer.Controls
{
    /// <summary>
    /// キーボードのキー配置（どのキーで何をするか）。ゲーム中に K キーで切り替えられ、選んだ配置はセーブされる。
    /// </summary>
    [Serializable]
    public class KeyboardLayout
    {
        public string id;
        public string displayName;
        public Key[] steerLeft;
        public Key[] steerRight;
        public Key[] throttle;
        public Key[] brake;
        public Key[] handbrake;
        public Key[] clutch;

        /// <summary>そのキーの組のどれかが押されているか。</summary>
        public static bool AnyPressed(Keyboard keyboard, Key[] keys)
        {
            foreach (Key k in keys)
                if (keyboard[k].isPressed) return true;
            return false;
        }

        /// <summary>画面に出すキーの名前（例: 「↑ / W」）。</summary>
        public static string Describe(Key[] keys)
        {
            var names = new List<string>();
            foreach (Key k in keys) names.Add(KeyName(k));
            return string.Join(" / ", names);
        }

        /// <summary>左右のキーを組にした名前（例: 「←→ / AD」）。</summary>
        public static string DescribePair(Key[] left, Key[] right)
        {
            var names = new List<string>();
            for (int i = 0; i < Math.Min(left.Length, right.Length); i++) names.Add(KeyName(left[i]) + KeyName(right[i]));
            return string.Join(" / ", names);
        }

        public static string KeyName(Key k)
        {
            switch (k)
            {
                case Key.LeftArrow: return "←";
                case Key.RightArrow: return "→";
                case Key.UpArrow: return "↑";
                case Key.DownArrow: return "↓";
                case Key.Space: return "Space";
                case Key.LeftShift: return "左Shift";
                case Key.RightShift: return "右Shift";
                default: return k.ToString();
            }
        }

        /// <summary>この配置で使うキーすべて（重なりの確認用）。</summary>
        public IEnumerable<Key> AllKeys()
        {
            foreach (Key[] group in new[] { steerLeft, steerRight, throttle, brake, handbrake, clutch })
                foreach (Key k in group) yield return k;
        }
    }

    /// <summary>用意してあるキー配置。</summary>
    public static class KeyboardLayouts
    {
        public static readonly KeyboardLayout[] All =
        {
            new KeyboardLayout
            {
                id = "space_brake", displayName = "Space=ブレーキ",
                steerLeft = new[] { Key.LeftArrow, Key.A }, steerRight = new[] { Key.RightArrow, Key.D },
                throttle = new[] { Key.UpArrow, Key.W }, brake = new[] { Key.Space },
                handbrake = new[] { Key.LeftShift }, clutch = new[] { Key.C }
            },
            new KeyboardLayout
            {
                id = "two_hands", displayName = "両手で分担（W/S + ←→）",
                steerLeft = new[] { Key.LeftArrow }, steerRight = new[] { Key.RightArrow },
                throttle = new[] { Key.W }, brake = new[] { Key.S },
                handbrake = new[] { Key.Space }, clutch = new[] { Key.LeftShift }
            },
            new KeyboardLayout
            {
                id = "zx", displayName = "Z=ブレーキ / X=アクセル",
                steerLeft = new[] { Key.LeftArrow }, steerRight = new[] { Key.RightArrow },
                throttle = new[] { Key.X }, brake = new[] { Key.Z },
                handbrake = new[] { Key.Space }, clutch = new[] { Key.C }
            },
            new KeyboardLayout
            {
                id = "arrows", displayName = "矢印キー（↑=アクセル / ↓=ブレーキ）",
                steerLeft = new[] { Key.LeftArrow, Key.A }, steerRight = new[] { Key.RightArrow, Key.D },
                throttle = new[] { Key.UpArrow, Key.W }, brake = new[] { Key.DownArrow, Key.S },
                handbrake = new[] { Key.Space }, clutch = new[] { Key.LeftShift }
            }
        };

        public static KeyboardLayout Default => All[0];

        /// <summary>名前から配置を探す（見つからなければ最初の配置）。</summary>
        public static KeyboardLayout Find(string id)
        {
            foreach (KeyboardLayout layout in All)
                if (layout.id == id) return layout;
            return Default;
        }

        /// <summary>次の配置。</summary>
        public static KeyboardLayout Next(KeyboardLayout current)
        {
            int i = Array.IndexOf(All, current);
            return All[(i + 1) % All.Length];
        }
    }
}
