namespace KefuTimer.Models;

/// <summary>
/// BGMや終了音として使用する音声ファイルの情報を表します。
/// </summary>
/// <param name="DisplayName">画面上に表示するファイル名。</param>
/// <param name="FilePath">音声ファイルの絶対パス。</param>
public sealed record AudioTrack(string DisplayName, string FilePath);
