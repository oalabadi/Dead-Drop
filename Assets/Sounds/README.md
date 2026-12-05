# Sounds

Every game sound lives here. To swap one, drop in your own file with the SAME name
(wav, ogg or mp3 all work, delete the old one if the extension differs).
Unity relinks them on its own (or run Tools > Dead Drop > Sounds > Relink Sounds).

Names ending in _01, _02... are variants: one is picked at random each time.
You can add more (e.g. Footstep_Walk_05) or remove some.

| File | When it plays |
|---|---|
| Footstep_Walk_XX | each step while walking (quieter when crouching) |
| Footstep_Run_XX | each step while sprinting |
| Van_Idle | engine loop at idle, recorded at ~850 rpm (looped, pitched by rpm) |
| Van_Engine | engine loop under load, recorded at ~2000 rpm (looped, pitched by rpm) |
| Van_GearShift | every gear change |
| Van_Crash_XX | van hits something hard (louder for harder hits) |
| Mission_Accept | a delivery is accepted |
| Mission_Abandon | a delivery is abandoned or fails |
| Mission_Complete | the pay comes in ("Delivered! +$X") |
| Shop_Buy | something bought from the shop |
| Upgrade_Buy | an upgrade bought |

Loops (Van_Idle, Van_Engine) should loop seamlessly. If your recording is at a different
rpm, change "Idle Clip Rpm" / "Engine Clip Rpm" on the VanAudio component of the Van prefab.

The current files are synthesised placeholders (Tools > Dead Drop > Sounds > Generate Missing
Sounds only fills in names that are missing, it never overwrites).
