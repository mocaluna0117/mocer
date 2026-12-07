namespace Mocer.Story
{
    /// <summary>出来事の種類。</summary>
    public enum StepKind
    {
        Talk,      // 会話の画面（台詞のファイルの場面を 1 つ見せる）
        Drive,     // 走る（シーンを読み込み、助手席の人が短く言う。目標をこなすと次へ）
        ChooseCar, // 工場の中古車から 1 台を選ぶ
    }

    /// <summary>走る出来事の種類（StoryDrive が、種類ごとに目標と台詞を出す）。</summary>
    public enum DriveKind
    {
        ParkingLot, // 序章 3: 夜の駐車場（テスト広場）。操作・止まる・円を描くはじめてのドリフト
        Kirisaka,   // 序章 4・5: 夜の霧坂。走行ラインの色とブレーキの目安。終わり近くで後ろの車に抜かれる
    }

    /// <summary>ストーリーの出来事 1 つ。</summary>
    public class StoryStep
    {
        public StepKind kind;
        public string section;  // Talk: 台詞のファイルの場面の名前
        public DriveKind drive; // Drive: 走る出来事の種類

        public static StoryStep Talk(string section) => new StoryStep { kind = StepKind.Talk, section = section };
        public static StoryStep Drive(DriveKind drive) => new StoryStep { kind = StepKind.Drive, drive = drive };
        public static StoryStep ChooseCar() => new StoryStep { kind = StepKind.ChooseCar };

        /// <summary>走る出来事で読み込むシーン。</summary>
        public string Scene => drive == DriveKind.ParkingLot ? "SkidPad" : "Touge";
    }

    /// <summary>
    /// 章ごとの出来事の並び（docs/story.md の 4 節「各章の出来事」）。台詞は Resources/Story/&lt;章&gt;.txt。
    /// いまは序章だけ（2026-12-07）。
    /// </summary>
    public static class StoryChapters
    {
        /// <summary>序章「夜の霧坂」の台詞のファイル（Resources/Story/prologue.txt）。</summary>
        public const string PrologueScript = "prologue";

        public static readonly StoryStep[] Prologue =
        {
            StoryStep.Talk("1_霧坂の夜"),          // 1. 家の車で霧坂を下り、壊してしまう
            StoryStep.Talk("2_工場"),              // 2. 鷲尾の工場。「理屈はいい。走ってみろ」
            StoryStep.Drive(DriveKind.ParkingLot), // 3. 夜の駐車場。鷲尾が助手席から教える
            StoryStep.Drive(DriveKind.Kirisaka),   // 4・5. 霧坂。終わり近くで御堂に抜かれる
            StoryStep.Talk("5_工場_車がほしい"),    // 6. 自分の車がほしい
            StoryStep.ChooseCar(),                 //    中古車 6 台から選ぶ（お金は鷲尾に借りる）
            StoryStep.Talk("6_工場_決めた"),        //    序章おわり
        };

        /// <summary>その章の出来事の並び（まだ作っていない章は空）。</summary>
        public static StoryStep[] Steps(int chapter) => chapter == 0 ? Prologue : new StoryStep[0];

        /// <summary>その章の台詞のファイルの名前。</summary>
        public static string ScriptName(int chapter) => chapter == 0 ? PrologueScript : "";

        /// <summary>章の名前（画面に出す。名前は仮。作ってから決める）。</summary>
        public static string ChapterTitle(int chapter) => chapter == 0 ? "序章「夜の霧坂」" : $"{chapter} 章";

        /// <summary>いま作ってある章を、すべて終えたか。</summary>
        public static bool Finished(Mocer.Save.StoryState s) => s.started && s.chapter == 0 && s.step >= Prologue.Length;
    }
}
