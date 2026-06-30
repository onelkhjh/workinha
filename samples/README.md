# Demo Media

## `videos/demo.mp4`

- Dataset: HPWREN Fire Ignition image Library (FIgLib)
- Sequence: `20160604_FIRE_rm-n-mobo-c`
- Source page: https://cdn.hpwren.ucsd.edu/HPWREN-FIgLib-Data/20160604_FIRE_rm-n-mobo-c/index.html
- Dataset page: https://www.hpwren.ucsd.edu/FIgLib/
- Composition: 81 fixed-camera images spanning 40 minutes before and after ignition
- Local video: 2048 × 1536, 4 FPS, 20.25 seconds
- Local size: 32,286,710 bytes
- SHA-256: `14048EA878CDB6255A5F2D2B555B7C525448BFA0A82C78942B817D4583E21571`
- Evaluation label: scene-level positive for wildfire smoke

This is the default GUI and detector demo because its fixed-view early-smoke domain is closer to the Pyronear model than close-range drone fire footage.

## `videos/drone-burn.mp4`

- Title: *Prescribed Burn — Tall Timbers Research Station, FL (Footage of Drone)*
- Producer: U.S. Geological Survey
- Date: 2017-04-19
- Duration stated by source: 27 seconds
- Source page: https://www.usgs.gov/media/videos/prescribed-burn-tall-timbers-research-station-fl-footage-drone
- Direct media URL: https://usgs-ocapsv2-public-input-media.s3.us-west-2.amazonaws.com/assets/palladium/production/s3fs-public/DroneBurnFloat.mp4
- License/status: Public Domain, as stated on the USGS source page
- Local size: 37,694,239 bytes
- SHA-256: `50F37FA4FAAB30003BA4FCD37E4512A2066E72D9E6421AF60A781F854C2352A6`

The video is a development and integration sample. It is not labeled ground truth and must not be used alone to report model accuracy.

The binary video is excluded from Git by `.gitignore`. Download it from the direct media URL and verify the checksum when setting up another machine.

## `videos/negative.mp4`

- Title: *Aerial footage of the Green River in Ouray National Wildlife Refuge*
- Producer: U.S. Geological Survey
- Date: 2025-07-08
- Duration stated by source: 48 seconds
- Source page: https://www.usgs.gov/media/videos/aerial-footage-green-river-ouray-national-wildlife-refuge
- Direct media URL: https://usgs-ocapsv2-public-input-media.s3.us-west-2.amazonaws.com/assets/palladium/production/s3fs-public/media/video/P0750075_-_Trim2.mp4
- License/status: Public Domain, as stated on the USGS source page
- Local size: 28,326,346 bytes
- SHA-256: `8155B9E23F415BFE2F398BBF2F08625A8632152D624C39892613508E657120F5`
- Evaluation label: scene-level negative for smoke/fire

This label is based on the source description and visual scenario, not frame-level expert annotation.
