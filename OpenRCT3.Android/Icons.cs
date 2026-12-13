// AndroidIcons
//
// The desktop Icons helper loads an embedded .ico through System.Drawing,
// which Android does not support. Here the launcher icon is read from the
// application's own resources as an Android bitmap instead.

using Android.App;
using Activity = Android.App.Activity;
using Android.Graphics;

namespace OpenRCT3.Android;

/// <summary>Android replacement for the desktop <c>Icons</c> helper.</summary>
public static class Icons {
  /// <summary>Decodes the application's launcher icon, or null when it has none.</summary>
  public static Bitmap? LoadLauncherIcon(Activity activity) {
    var iconId = activity.ApplicationInfo?.Icon;
    return iconId is > 0 ? BitmapFactory.DecodeResource(activity.Resources, iconId.Value) : null;
  }
}
