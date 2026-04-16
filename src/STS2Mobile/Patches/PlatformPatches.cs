using System;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Saves;

namespace STS2Mobile.Patches;

// Disables desktop-only platform features that are unavailable or unnecessary on mobile:
// Steam initialization, Sentry crash reporting, system info logging, and telemetry opt-in.
public static class PlatformPatches
{
    public static void Apply(Harmony harmony)
    {
        PatchHelper.Patch(
            harmony,
            typeof(NGame),
            "InitializePlatform",
            prefix: PatchHelper.Method(typeof(PlatformPatches), nameof(InitializePlatformPrefix))
        );

        PatchHelper.Patch(
            harmony,
            typeof(OsDebugInfo),
            "LogSystemInfo",
            prefix: PatchHelper.Method(typeof(PlatformPatches), nameof(SkipPrefix))
        );

        PatchHelper.PatchGetter(
            harmony,
            typeof(PrefsSave),
            "UploadData",
            prefix: PatchHelper.Method(typeof(PlatformPatches), nameof(ReturnFalsePrefix))
        );

        // NullPlatformUtilStrategy's constructor calls CreateDirectory(".") which
        // fails on Android because "." is not a valid absolute Godot path.
        PatchHelper.Patch(
            harmony,
            typeof(GodotFileIo),
            "CreateDirectory",
            prefix: PatchHelper.Method(typeof(PlatformPatches), nameof(CreateDirectoryPrefix))
        );

        // Skip Sentry crash reporting. Not useful for our mobile port and the
        // Sentry GDExtension is not bundled in the Android build.
        PatchHelper.Patch(
            harmony,
            typeof(SentryService),
            "Initialize",
            prefix: PatchHelper.Method(typeof(PlatformPatches), nameof(SkipPrefix))
        );

        // Sanitize locale string for devices (e.g. Pixel 7 Pro) that return
        // BCP 47 Unicode extensions like "en-US-#u-fw-mon-mu-celsius" which
        // .NET CultureInfo cannot parse.
        var nullStrategyType = typeof(NGame).Assembly.GetType(
            "MegaCrit.Sts2.Core.Platform.Null.NullPlatformUtilStrategy"
        );
        if (nullStrategyType != null)
        {
            PatchHelper.Patch(
                harmony,
                nullStrategyType,
                "GetThreeLetterLanguageCode",
                prefix: PatchHelper.Method(typeof(PlatformPatches), nameof(GetThreeLetterLanguageCodePrefix))
            );
        }
        else
        {
            PatchHelper.Log("WARNING: NullPlatformUtilStrategy not found, locale patch skipped");
        }
    }

    public static bool InitializePlatformPrefix(ref Task<bool> __result)
    {
        PatchHelper.Log("Skipping Steam initialization (mobile)");
        __result = Task.FromResult(true);
        return false;
    }

    public static bool SkipPrefix() => false;

    public static bool ReturnFalsePrefix(ref bool __result)
    {
        __result = false;
        return false;
    }

    public static bool GetThreeLetterLanguageCodePrefix(ref string __result)
    {
        try
        {
            var localeName = CultureInfo.CurrentCulture.Name;
            // Strip BCP 47 Unicode extensions (-u-... or -#u-...) that some
            // Android devices append (e.g. Pixel 7 Pro: "en-US-#u-fw-mon-mu-celsius").
            var sanitized = Regex.Replace(localeName, @"[-#]u-.*$", "");

            if (string.IsNullOrEmpty(sanitized))
                sanitized = "en-US";

            var culture = new CultureInfo(sanitized);
            __result = culture.ThreeLetterISOLanguageName;
        }
        catch (Exception ex)
        {
            PatchHelper.Log($"GetThreeLetterLanguageCode fallback to 'eng': {ex.Message}");
            __result = "eng";
        }
        return false;
    }

    // Skip paths that aren't valid Godot absolute paths (must contain "://").
    public static bool CreateDirectoryPrefix(GodotFileIo __instance, string directoryPath)
    {
        var fullPath = __instance.GetFullPath(directoryPath);
        if (!fullPath.Contains("://"))
            return false;
        return true;
    }
}
