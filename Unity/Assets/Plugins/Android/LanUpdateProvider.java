package com.asciihero.updates;

import android.app.Activity;
import android.content.BroadcastReceiver;
import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.content.pm.Signature;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.Build;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import android.provider.Settings;

import java.io.File;
import java.io.FileNotFoundException;
import java.util.Arrays;

public final class LanUpdateProvider extends ContentProvider {
    private static final String APK_TYPE = "application/vnd.android.package-archive";
    private static final String PREFS = "lan_apk_install";
    private static final String EXPECTED = "expected";

    public static long version(Activity activity) throws PackageManager.NameNotFoundException {
        return versionCode(activity.getPackageManager().getPackageInfo(activity.getPackageName(), 0));
    }

    private static long versionCode(PackageInfo info) {
        return Build.VERSION.SDK_INT >= 28 ? info.getLongVersionCode() : info.versionCode;
    }

    public static String sourceApk(Activity activity) {
        android.content.pm.ApplicationInfo app = activity.getApplicationInfo();
        if (app.splitSourceDirs != null && app.splitSourceDirs.length != 0) return null;
        return app.sourceDir;
    }

    public static String updateDirectory(Activity activity) {
        return cacheDirectory(activity).getAbsolutePath();
    }

    private static File cacheDirectory(Context context) {
        return new File(context.getCacheDir(), "lan-update");
    }

    private static Signature[] signers(PackageInfo info) {
        if (Build.VERSION.SDK_INT >= 28)
            return info.signingInfo == null ? null : info.signingInfo.getApkContentsSigners();
        return info.signatures;
    }

    public static boolean validate(Activity activity, String path, long expected)
            throws PackageManager.NameNotFoundException {
        PackageManager manager = activity.getPackageManager();
        int flags = Build.VERSION.SDK_INT >= 28
                ? PackageManager.GET_SIGNING_CERTIFICATES : PackageManager.GET_SIGNATURES;
        PackageInfo installed = manager.getPackageInfo(activity.getPackageName(), flags);
        PackageInfo incoming = manager.getPackageArchiveInfo(path, flags);
        if (incoming == null || !installed.packageName.equals(incoming.packageName) ||
                versionCode(incoming) != expected || expected <= versionCode(installed)) return false;
        Signature[] signing = signers(installed);
        return signing != null && signing.length > 0 && Arrays.equals(signing, signers(incoming));
    }

    public static boolean install(Activity activity, String path, long expected)
            throws PackageManager.NameNotFoundException {
        if (!validate(activity, path, expected)) throw new IllegalArgumentException("Invalid update APK");
        if (Build.VERSION.SDK_INT >= 26 && !activity.getPackageManager().canRequestPackageInstalls()) {
            Intent settings = new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                    Uri.parse("package:" + activity.getPackageName()));
            activity.startActivity(settings);
            return false;
        }
        Uri uri = new Uri.Builder().scheme("content")
                .authority(activity.getPackageName() + ".lanupdate").appendPath("apk")
                .appendPath(new File(path).getName()).build();
        Intent installer = new Intent(Intent.ACTION_VIEW);
        installer.setDataAndType(uri, APK_TYPE);
        installer.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        activity.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putLong(EXPECTED, expected).commit();
        activity.startActivity(installer);
        return true;
    }

    private File file(Uri uri) {
        if (uri.getPathSegments().size() != 2 || !"apk".equals(uri.getPathSegments().get(0)))
            throw new IllegalArgumentException("Invalid update URI");
        String name = uri.getLastPathSegment();
        if (name == null || !name.matches("[a-f0-9]{32}\\.apk")) throw new IllegalArgumentException("Invalid APK name");
        return new File(cacheDirectory(getContext()), name);
    }

    @Override public boolean onCreate() { return true; }
    @Override public String getType(Uri uri) { return APK_TYPE; }

    @Override public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        if (!"r".equals(mode)) throw new FileNotFoundException("Read-only APK");
        return ParcelFileDescriptor.open(file(uri), ParcelFileDescriptor.MODE_READ_ONLY);
    }

    @Override public Cursor query(Uri uri, String[] projection, String selection, String[] args, String order) {
        File apk = file(uri);
        String[] columns = projection != null ? projection : new String[]{OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE};
        MatrixCursor cursor = new MatrixCursor(columns);
        if (!apk.isFile()) return cursor;
        MatrixCursor.RowBuilder row = cursor.newRow();
        for (String column : columns)
            row.add(OpenableColumns.SIZE.equals(column) ? apk.length() :
                    OpenableColumns.DISPLAY_NAME.equals(column) ? "AsciiHero.apk" : null);
        return cursor;
    }

    @Override public Uri insert(Uri uri, ContentValues values) { throw new UnsupportedOperationException(); }
    @Override public int update(Uri uri, ContentValues values, String selection, String[] args) { throw new UnsupportedOperationException(); }
    @Override public int delete(Uri uri, String selection, String[] args) { throw new UnsupportedOperationException(); }

    public static final class RestartReceiver extends BroadcastReceiver {
        @Override public void onReceive(Context context, Intent intent) {
            if (!Intent.ACTION_MY_PACKAGE_REPLACED.equals(intent.getAction())) return;
            android.content.SharedPreferences prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
            long expected = prefs.getLong(EXPECTED, 0);
            if (expected <= 0) return;
            prefs.edit().remove(EXPECTED).apply();
            try {
                PackageManager manager = context.getPackageManager();
                if (versionCode(manager.getPackageInfo(context.getPackageName(), 0)) != expected) return;
                Intent launch = manager.getLaunchIntentForPackage(context.getPackageName());
                if (launch != null) context.startActivity(launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            } catch (PackageManager.NameNotFoundException | RuntimeException ignored) {
                // Some Android versions block background relaunch. The launcher can open the installed version.
            }
        }
    }
}
