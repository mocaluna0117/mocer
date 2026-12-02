using UnityEngine;

namespace Mocer.Hud
{
    /// <summary>
    /// 画面の中央下に、短いお知らせ（「タイヤを交換しました」など）を出す。どこからでも呼べる。
    /// </summary>
    public static class GameMessages
    {
        public static string Text { get; private set; } = "";
        public static Color Color { get; private set; } = Color.white;

        /// <summary>お知らせが出た時刻（Time.unscaledTime）。</summary>
        public static float PostedAt { get; private set; } = -999f;

        public static float Duration { get; private set; }

        public static bool Visible => Time.unscaledTime - PostedAt < Duration;

        public static void Post(string text, float seconds = 3f)
        {
            Post(text, Color.white, seconds);
        }

        public static void Post(string text, Color color, float seconds = 3f)
        {
            Text = text;
            Color = color;
            Duration = seconds;
            PostedAt = Time.unscaledTime;
        }
    }
}
