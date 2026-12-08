# Studio Navigator (Unity, Android)

Unity version of the studio AR navigator: point the phone at the QR on the window, the app lines up the studio model on the real room, you pick **Door** (or type it), and arrows on the floor plus a floating arrow lead you there.

Built with AR Foundation 6.5 + Google ARCore, for Android phones such as Samsung Galaxy.

## What you need

- A computer (Windows or Mac) with **Unity Hub**: https://unity.com/download
- **Unity 6.5** (6000.5) installed from Unity Hub **with "Android Build Support"** ticked, and under it **OpenJDK** and **Android SDK & NDK Tools** ticked too. (Other Unity 6 versions: change the AR Foundation / ARCore versions in Packages/manifest.json to the ones Package Manager offers.)
- The Samsung phone and a USB cable.
- The printed QR (`qr.pdf` at the root of this repo, printed at 100 %), taped flat in the centre of the window.

## Step by step

1. **Get the code.** On GitHub, click the green **Code** button > **Download ZIP**, and unzip it. (Or `git clone` the repo.)
2. **Open the project.** In Unity Hub: **Add > Add project from disk**, choose the folder `unity/StudioNavUnity`. Open it with your Unity 6 version (if Hub asks about the version, pick yours and confirm).
3. **Wait for the first import** (a few minutes). If Unity asks *"enable the new Input System backends?"* or asks to restart, click **Yes**.
4. **Setup runs by itself** and shows a "Studio Nav – Setup finished" window. It switches to Android, turns on ARCore, sets the phone settings and creates the scene. If you don't see it, use the top menu **Studio Nav > Set up project**.
   - Check once: **Edit > Project Settings > XR Plug-in Management**, **Android** tab (robot icon): **ARCore** must be ticked.
5. **Prepare the Samsung.** Settings > About phone > Software information > tap **Build number** 7 times. Then Settings > **Developer options** > turn on **USB debugging**. Plug the phone in and accept "Allow USB debugging".
6. **Build.** In Unity: **File > Build And Run** (or File > Build Profiles > Android > Build And Run). Save the APK anywhere (e.g. `Builds/studionav.apk`). The first build takes 5 to 15 minutes. The app opens on the phone by itself.
7. If the phone asks to install **Google Play Services for AR**, accept.

## Using the app

1. Stand 0.5 to 1.5 m from the window, facing the QR, and point the camera at it. Hold still for a second: "QR found, hold still… 10/10".
2. The studio model appears as a faint ghost over the room, with a cyan square on the QR. Check that the ghost walls match the real walls.
3. Type a place or tap **Door**. Follow the floor arrows and the floating arrow. The door gets an orange outline and a beam.
4. Buttons: **Re-scan QR** (line up again), **Hide model**, **Adjust** (move the model 2 cm or turn it 0.5° if it's a bit off).

If the ghost is too big or too small (walls too far or too close), the printed QR size is wrong:
measure the **black square** with a ruler, then **Re-scan QR > QR size** and enter that width. It should be 15.0 cm.

If the camera never finds the QR, use the backup: hold the phone **flat against the QR, screen towards you**, and tap **Align by touching the QR**.

## Preview on the PC

Press **Play** in Unity: no phone needed. The building appears with the QR square, you pick a place and see the route line and arrows from where the camera stands.
Fly with **W A S D**, **Q / E** (down / up), hold the **right mouse button** to look, **Shift** to go faster.
**Theme** switches the colour set (Cyan, Neon, Gold, Minimal, Night); **Show/Hide route line** toggles the line on the floor. Both are also on the Studio Navigator object in the Inspector.

## How it works (and how to add floors)

- `Assets/StudioNav/Resources/StudioNav/studio_obj.bytes` is `studio.obj` (Fusion export, **cm, Z up**). It is read exactly: Unity metres = cm / 100, with Fusion Z becoming Unity Y. Nothing is rescaled by eye.
- The QR is tracked with ARCore image tracking using the exact picture from `qr.pdf` and its real width, so distances come out in true metres.
- Walking routes come from a **NavMesh** built from the model on the phone. Stairs and ramps in the model become walkable, so a multi-floor building works with the same code.
- Everything is set on the **Studio Navigator** object in the scene (Inspector), in Fusion coordinates (cm, Z up):
  - **Anchors**: one per QR. Give each floor its own QR picture (a PNG with Read/Write enabled) and its centre / facing direction in the model.
  - **Destinations**: name, other words people may type, the floor point where arrows end, and an optional outline.
  - **Model Obj**: swap in a bigger model (export from Fusion as OBJ in cm, rename to `.bytes`).

Files: `Scripts/StudioNavigator.cs` (app), `Scripts/ObjMeshLoader.cs` (OBJ reader), `Scripts/StudioQr.cs` (the printed QR), `Scripts/BuildingData.cs` (anchors and destinations), `Editor/StudioNavSetup.cs` (one-click setup).
