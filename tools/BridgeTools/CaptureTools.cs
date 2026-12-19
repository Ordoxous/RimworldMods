using System;
using System.IO;
using RimBridgeServer.Sdk;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools;

// Reproduces the gravship cutscene's terrain capture (GravshipCapturer.BeginTerrainRender) on any rect, to check
// whether the capture camera renders what it was fitted to. Saves the PNG and the camera's state at render time
public sealed class CaptureTools
{
    private static object lastResult;

    [Tool("ordo/capture_test", Description = "Render the GravshipMask capture camera fitted to a cell rect, as the gravship cutscene does, and save the PNG. Returns at once; call ordo/capture_test_result a few frames later for the camera's state at render time and the file path. Default rect: the current view's centre, 30x30.")]
    public static object CaptureTest(
        [ToolParameter(Description = "Rect min x (default: view centre - 15)")] int minX = -1,
        [ToolParameter(Description = "Rect min z")] int minZ = -1,
        [ToolParameter(Description = "Rect width")] int width = 30,
        [ToolParameter(Description = "Rect height")] int height = 30,
        [ToolParameter(Description = "Output PNG path (default: the scratch folder under ~/.gabs/rimworld/captures)")] string path = null,
        [ToolParameter(Description = "Paint the rect's border concrete and put a steel wall inside its min corner first. Changes the map: test games only")] bool mark = false,
        [ToolParameter(Description = "Set GravshipCapturer.IsGravshipRenderInProgress while capturing, as the game does (default true). false shows what mods that check it would draw without that check")] bool asGravship = true)
    {
        Map map = Find.CurrentMap;
        if (map == null)
            return new { success = false, message = "No current map" };
        if (minX < 0 || minZ < 0)
        {
            IntVec3 centre = Find.CameraDriver.MapPosition;
            minX = centre.x - width / 2;
            minZ = centre.z - height / 2;
        }
        CellRect rect = new CellRect(minX, minZ, width, height);
        if (mark)
        {
            // Concrete border and a steel wall at the min corner, so the PNG shows where the rect is and which way is up
            foreach (IntVec3 c in rect.EdgeCells)
                if (c.InBounds(map))
                    map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
            IntVec3 corner = new IntVec3(minX + 1, 0, minZ + 1);
            if (corner.InBounds(map))
                GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), corner, map);
        }
        path ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gabs", "rimworld", "captures",
            $"capture-{DateTime.Now:HHmmss}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path));

        Camera cam = Current.SubcameraDriver.GetSubcamera(SubcameraDefOf.GravshipMask);
        cam.cullingMask = Find.Camera.cullingMask;
        cam.Fit(rect, 15f);
        object fitted = CamState(cam);
        int w = Mathf.RoundToInt(Screen.height * cam.aspect);
        int h = Screen.height;
        RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
        cam.targetTexture = rt;
        lastResult = new { done = false };
        GravshipCapturer.IsGravshipRenderInProgress = asGravship;
        int startFrame = Time.frameCount;
        OnPostRenderHook.HookOnce(cam, () =>
        {
            object atRender = CamState(cam);
            GravshipCapturer.IsGravshipRenderInProgress = false;
            cam.enabled = false;
            cam.targetTexture = null;
            Texture2D tex = rt.CreateTexture2D(TextureFormat.ARGB32, mipChain: false);
            tex.SaveAsPNG(path);
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);
            lastResult = new
            {
                done = true,
                path,
                frames = Time.frameCount - startFrame,
                rect = rect.ToString(),
                texture = $"{w}x{h}",
                fitted,
                atRender,
                mainCamera = CamState(Find.Camera),
                viewRect = Find.CameraDriver.CurrentViewRect.ToString()
            };
        });
        cam.enabled = true;
        return new { success = true, started = true, rect = rect.ToString(), path, fitted };
    }

    [Tool("ordo/capture_test_result", Description = "The result of the last ordo/capture_test: camera state when it rendered, and the PNG path.")]
    public static object CaptureTestResult() => lastResult ?? new { done = false, message = "No capture started" };

    private static object CamState(Camera cam) => new
    {
        position = cam.transform.position.ToString("F1"),
        rotation = cam.transform.rotation.eulerAngles.ToString("F0"),
        cam.orthographic,
        orthographicSize = cam.orthographicSize,
        cam.aspect,
        cam.cullingMask,
        target = cam.targetTexture == null ? null : $"{cam.targetTexture.width}x{cam.targetTexture.height}",
        projection = cam.projectionMatrix.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
    };
}
