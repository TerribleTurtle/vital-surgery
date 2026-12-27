Adds modded surgical stimulator support, Thorax-first or Head-first repair order in F12, and unified limb priority across all surgical items on SPT 5.0.x.

- Works with single- or multi-use surgical stimulators (with or without buffs) across hotbar tap, limb wheel, right-click Use, and Health-tab drag-and-drop; normal stims stay untouched.
- Adds the Vital Surgery Order F12 setting (Thorax first by default, or Head first) and applies Prioritize Vitals Over Limbs consistently across CMS, Surv12, and surgical stimulators without overriding custom vital orders from other mods.
- Shows blacked vitals and limbs together in the hold-hotbar wheel for surgical stimulators, stops multi-use stims from chain-injecting, and keeps limb charges from redirecting to a healthy Head.
- Fixes an SPT 5.0 hotbar quick-use bug that could double-trigger surgical items, while keeping tear-gas coughing intact.
- Vital Stim (v2.0.0+) compatibility: keeps walking active for SURG on Head and Thorax with its client plugin (CMS and Surv12 stay stationary); server-only setups stay stationary but keep the limb wheel and repeat-use guard.

Extract `VitalSurgery-2.1.0.zip` into your SPT root folder (the folder containing `SPT_Runtime/`) so the files land in `BepInEx/plugins/VitalSurgery/` (no server mod needed). Still on SPT 4.1.x? Download 1.1.0 under **Versions**.
