// AndroidFolderPicker
//
// Implements IFolderPicker on Android using the Storage Access Framework
// (ACTION_OPEN_DOCUMENT_TREE). The platform picker is asynchronous, so
// PickFolder starts it and returns null; the chosen path is delivered via
// Picked when the activity receives the result.

using System;
using Android.App;
using Activity = Android.App.Activity;
using Android.Content;
using OpenRCT3.Platforms;

namespace OpenRCT3.Android;

/// <summary>Folder picker backed by Android's document tree picker.</summary>
public sealed class FolderPicker(Activity activity) : IFolderPicker {
  private const int RequestCode = 0x51D3;

  /// <summary>Raised on the UI thread with the selected folder path.</summary>
  public event Action<string>? Picked;

  public string? PickFolder(string title, string? initialPath = null) {
    var intent = new Intent(Intent.ActionOpenDocumentTree);
    intent.AddFlags(ActivityFlags.GrantReadUriPermission);
    activity.StartActivityForResult(intent, RequestCode);
    return null;   // The result arrives through OnActivityResult.
  }

  /// <summary>Forwards the activity's result; call from MainActivity.OnActivityResult.</summary>
  public void OnActivityResult(int requestCode, Result resultCode, Intent? data) {
    if (requestCode != RequestCode || resultCode != Result.Ok || data?.Data == null) return;
    var path = ToPath(data.Data);
    if (path != null) Picked?.Invoke(path);
  }

  // content://com.android.externalstorage.documents/tree/primary%3AFolder -> /storage/emulated/0/Folder
  private static string? ToPath(global::Android.Net.Uri uri) {
    if (!string.Equals(uri.Authority, "com.android.externalstorage.documents", StringComparison.Ordinal))
      return null;
    var documentId = global::Android.Provider.DocumentsContract.GetTreeDocumentId(uri);
    if (documentId == null) return null;
    var parts = documentId.Split(':', 2);
    if (parts.Length != 2 || !string.Equals(parts[0], "primary", StringComparison.OrdinalIgnoreCase))
      return null;
    var root = global::Android.OS.Environment.ExternalStorageDirectory?.AbsolutePath;
    return root == null ? null : System.IO.Path.Combine(root, parts[1]);
  }

  public void Dispose() => GC.SuppressFinalize(this);
}
