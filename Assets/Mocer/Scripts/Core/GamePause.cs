using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mocer.Core
{
    /// <summary>
    /// ゲームの一時停止。止めている間はゲームの時間（物理・タイマー）と音を止める。
    /// 運転のキー（シフトやリセットなど）やコースのキー（やり直しなど）は、止めている間は効かないようにする。
    /// </summary>
    public static class GamePause
    {
        /// <summary>いま一時停止しているか。</summary>
        public static bool IsPaused { get; private set; }

        /// <summary>止めた/再開したとき。</summary>
        public static event Action<bool> Changed;

        static float resumeTimeScale = 1f;
        static int resumedFrame = -1;

        /// <summary>
        /// キーを受け付けないときか。止めている間と、再開したそのフレーム
        /// （メニューの「続ける」を Enter で押したとき、同じ Enter で「やり直し」まで動かないように）。
        /// </summary>
        public static bool InputBlocked => IsPaused || Time.frameCount == resumedFrame;

        public static void Set(bool paused)
        {
            if (paused == IsPaused) return;
            IsPaused = paused;
            if (paused)
            {
                resumeTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
                Time.timeScale = 0f;
            }
            else
            {
                Time.timeScale = resumeTimeScale;
                resumedFrame = Time.frameCount;
            }
            AudioListener.pause = paused;
            Changed?.Invoke(paused);
        }

        // 別のシーンへ移ったら、必ず止めた状態を解く（止まったまま次のシーンが始まらないように）
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Init()
        {
            IsPaused = false;
            resumeTimeScale = 1f;
            resumedFrame = -1;
            Changed = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) Set(false);
        }
    }
}
