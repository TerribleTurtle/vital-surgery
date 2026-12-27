Adds modded surgical stimulator support, a configurable Head vs. Thorax repair order, and unified limb priority across surgical items on SPT 4.1.x.

- Supports modded surgical stimulators (Stimulator items that repair destroyed body parts) across hotbar tap, hold-hotbar limb wheel, right-click `Use`, and Health-tab drag-and-drop while keeping normal stims (`Propital`, `SJ6`, `SJ12`) untouched.
- Adds the `Vital Surgery Order` F12 setting (`ThoraxFirst` default, or `HeadFirst`) and unifies `Prioritize Vitals Over Limbs` across CMS, Surv12, and surgical stimulators without overriding third-party vital priority orders.
- Shows blacked vitals and treatable non-vital limbs together in the hold-hotbar limb wheel for surgical stimulators, prevents multi-use (`maxHpResource >= 2`) chain-injection loops, and intercepts non-vital limb targets before vanilla can redirect charges to a healthy Head.
- Aligns SPT `4.1` buff-less surgical stimulator limb tie-breaks (Stomach -> Legs -> Arms) with SPT `5.0`, preserves vanilla start delays, and isolates quick-slot post-apply errors from double-triggering.
- `Vital Stim` (`v1.0.0+`) compatibility: with `Vital Stim`'s client plugin installed, walking while injecting stays active for `SURG` on Head and Thorax (CMS and Surv12 stay stationary); if `Vital Stim` runs server-only, `Vital Surgery` still covers the limb wheel, loop guard, and SPT `4.1` limb targeting while `SURG` injections stay stationary.

Extract `VitalSurgery-1.1.0.zip` into your SPT root folder (the folder containing `SPT_Runtime/`) so the files land in `BepInEx/plugins/VitalSurgery/` (no server mod needed). On SPT `5.0.x`? Download `2.1.0` under **Versions**. For FIKA co-op, install `BepInEx/plugins/VitalSurgery/` on player clients.
