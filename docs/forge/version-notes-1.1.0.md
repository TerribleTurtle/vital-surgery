Adds support for modded surgical stimulators, lets you pick Head vs. Thorax repair order in F12, and unifies limb priority across all surgical items on SPT `4.1.x`.

- Works with modded surgical stimulators (single- or multi-use, with or without buffs) across hotbar tap, limb wheel, right-click Use, and Health-tab drag-and-drop, leaving normal stims (Propital, SJ6, SJ12) alone.
- Adds the `Vital Surgery Order` F12 setting (`ThoraxFirst` default, or `HeadFirst`) and unifies `Prioritize Vitals Over Limbs` across CMS, Surv12, and surgical stimulators without overriding third-party vital priority orders.
- Shows blacked vitals and limbs together in the hold-hotbar wheel for surgical stimulators, stops multi-use chain-injection loops, and prevents vanilla from redirecting limb charges to a healthy Head.
- Aligns SPT `4.1` buff-less surgical stimulator limb tie-breaks (Stomach -> Legs -> Arms) with SPT `5.0`, preserves vanilla start delays, and isolates quick-slot post-apply errors from double-triggering.
- `Vital Stim` (`v1.0.0+`) compatibility: walking stays active for `SURG` on Head and Thorax with its client plugin (CMS and Surv12 stay stationary); server-only mode still gets the limb wheel, loop guard, and SPT 4.1 targeting.

Extract `VitalSurgery-1.1.0.zip` into your SPT root folder (the folder containing `SPT_Runtime/`) so the files land in `BepInEx/plugins/VitalSurgery/` (no server mod needed). On SPT `5.0.x`? Download `2.1.0` under **Versions**.
