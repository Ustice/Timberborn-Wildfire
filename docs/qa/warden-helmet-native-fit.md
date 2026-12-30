# Warden helmet fit

The [wearable helmet](../../scripts/art/warden_helmet.py) is built in adult head coordinates. The brim rises above the ears and drops behind them. A raised seam follows the orange crown to the front plate. Its width is 0.246 units, between the native Pilot Helmet (0.224) and Farmer Hat (0.260) measured on an adult.

The [adult blueprint](../../src/Wildfire.Timberborn/Data/Characters/Beaver/BeaverAdult.blueprint.json) attaches the mesh to `#Head` at unit scale, offset (0, 0.073, −0.006) and pitch −7°. The socket origin sits below the correct brow height. A zero offset hid both eyes in the standing spray pose. The old GLB and building preview have a different origin and scale. Keep them separate from the wearable export.

## Rebuild and verify

With the [Timbermesh exporter](../../art/fire-response/GAME-ASSETS.md) installed, run these commands from the development root.

```sh
blender --background --factory-startup --python-exit-code 1 --python scripts/art/export_warden_attachments.py
bun test ./tests/warden-helmet-origin.test.ts
```

The exporter checks every exported vertex against the modeled positions before applying the attachment transform. The test measures the transformed crown, brim, ear arches and neck edge. The [native import probe](../../scripts/qa/warden-attachments/README.md) covers loading and reset. It cannot verify fit on a moving beaver.

Use the [disposable Warden trial](../../scripts/qa/warden/README.md) to compare the same three paused application views and the return to the station. Inspect eye clearance, ear position, the tank cap under the rear brim, movement with the head, and hiding all four pieces on idle. Check the saved water balance and both spray steps. The standing and running checks do not cover every stair or carrying pose.
