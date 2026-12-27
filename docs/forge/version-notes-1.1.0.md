Adds modded surgical stimulator support, Thorax-first or Head-first repair order in F12, and unified limb priority across all surgical items on SPT 4.1.x.

- Works with single- or multi-use surgical stimulators (with or without buffs) across hotbar tap, limb wheel, right-click Use, and Health-tab drag-and-drop; normal stims stay untouched.
- Adds the Vital Surgery Order F12 setting (Thorax first by default, or Head first) and applies Prioritize Vitals Over Limbs consistently across CMS, Surv12, and surgical stimulators without overriding custom vital orders from other mods.
- Shows blacked vitals and limbs together in the hold-hotbar wheel for surgical stimulators, stops multi-use stims from chain-injecting, and keeps limb charges from redirecting to a healthy Head.
- Matches SPT 5.0 limb tie-break order (Stomach, then legs, then arms) for buff-less surgical stimulators, keeps vanilla use start delays, and stops hotbar errors from double-triggering.
- Vital Stim (v1.0.0+) compatibility: keeps walking active for SURG on Head and Thorax with its client plugin; server-only setups stay stationary but keep the limb wheel, repeat-use guard, and SPT 4.1 limb targeting.

Extract `VitalSurgery-1.1.0.zip` into your SPT root folder (the folder containing `BepInEx/`) so the files land in `BepInEx/plugins/VitalSurgery/` (no server mod needed). On SPT 5.0.x? Download 2.1.0 under **Versions**.
