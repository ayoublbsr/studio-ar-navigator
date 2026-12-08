# Studio AR navigator

WebXR app (Android Chrome + three.js): scan the QR code taped in the centre of the studio window, pick a place (Door), and follow 3D arrows.

- `index.html`, `app.js`: the app. QR placement settings are in the app's "QR code placement" panel (defaults: window wall, 2.65 m from the door-wall corner, centre 1.25 m high, 15 cm print).
- `qr.pdf`: printable 15 cm QR (print at 100%).
- `studio.obj`: studio model (cm, Z up), shown as a wireframe to check the alignment.
- `lib/`: three.js 0.187 and jsQR 1.4.0.

## Unity version (Android app)

`unity/StudioNavUnity` is a Unity 6 + AR Foundation/ARCore version that you install on the phone. Build steps: [unity/README.md](unity/README.md).
