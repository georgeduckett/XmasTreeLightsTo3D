Xmas Tree to 3D
----

Some C# code inspired by harvards code [here](https://github.com/GSD6338/XmasTree).

**Running the app:**

This can be ran as a web app hosted in something like IIS, or within Docker.

Here's an example `compose.yaml`:

```
services:
  treelights:
    build:
      context: https://github.com/georgeduckett/xmastreelightsto3d.git#main
      dockerfile: TreeLightsWeb/Dockerfile
    pull_policy: build
    container_name: treelights
    ports:
      - 8080:8080
    volumes:
      - /opt/dockerdata/dataprotectionkeys:/home/app/.aspnet/DataProtection-Keys
      - /opt/dockerdata/treelights/config:/app/wwwroot/Config
      - /opt/dockerdata/treelights/capturedimages:/app/wwwroot/CapturedImages
    environment:
      TreeURIBase: http://192.168.0.70
    restart: unless-stopped
```
I've not yet published it as a proper docker image so it's getting it straight from github and building the solution.

The container runs as the non-root `app` user (UID 1654), so the folders you mount need to be writable by it, e.g. `sudo chown -R 1654:1654 /opt/dockerdata/dataprotectionkeys /opt/dockerdata/treelights`. If you're upgrading from an older version that ran as root, run that once before starting the new container. The image also has a health check (`/healthz`), so `docker ps` shows whether it's healthy.

The app serves plain HTTP and doesn't redirect to HTTPS unless you ask it to. If you host it behind HTTPS (e.g. in IIS with a certificate) and want HTTP redirected, set `ForceHttps` to `true` (as an environment variable or in `appsettings.json`); that also turns on HSTS.

**How to use**

The program connects to a WLED instance at the environmental variable `TreeURIBase`. It expects all LEDs to be one long segment in WLED. The WLED controller needs a fairly reliable wifi connection (or ethernet) otherwise the animations will stall, as will the image capture routine.

You then need to capture all the tree images. This is by far the most time-consuming bit, and the one you want to get right. Make sure the camera can see the whole tree (at least all LEDs). Try to remove / reduce any reflections. When processessing the images you can blank the left and right of the images to help with some of that, but I don't have much to deal with things like reflecting off the floor, or maybe a back wall. Best is to have the tree not right up against a wall if possible, with maybe something non-reflective under it, ideally. You'll need to run the image capture routine once per rotation, for 8 rotations. When rotating make sure the whole tree rotates as some trees have the main 'trunk' able to rotate free of the base so if you rotate the base a branch could get stuck and not be properly rotated; you could always put something on one of the branches (non reflective though!) to ensure it's rotated properly. The capture page shows which directions have been captured (and moves on to the next one when a capture finishes), but do still keep track of which way the tree is facing!

Before the first capture, press *Measure camera latency*: it switches the tree on and off a few times to see how long your camera takes to show a change, and suggests the shortest settle delay that's still safe. That delay is what decides how long a capture takes (the default of 200 ms is conservative), but too short and an image will still show the previous LED. Keep the capture page visible while it runs; if the tab is hidden or minimised the capture pauses until it's back. If the tree stops responding the capture pauses and keeps retrying (the page says so); I find a reboot of the WLED power does the trick, and it then carries on from where it got to. The page can also be reloaded, or the capture stopped and resumed later. A direction's previous images are only replaced once a new capture of it completes, and re-capturing a direction clears image processing's cached results for it.

The next step is to process the images. There are various controls you can tweak; I've used what seems to work best for me, and probably for you too. One key aspect is that as part of the procesing we need to solve linear systems. We can do that either using a C implementation, or using the Math.NET library. I have found that the C library seems a little better, in that fewer LED locations need correcting however it only works when running on windows as the NuGet package [HSG.Numerics](https://www.nuget.org/packages/HSG.Numerics) only provides that. What you can do is run the app somewhere else (debug mode is fine) just to process the images, then host it in docker; the C library is only used during the procesing of the images. Just make sure to copy the captured images from where they were captured to the instance where you're running the C library (it expects them in `wwwroot/CapturedImages`).

Once that's done the tree is usable and the animations on the homepage should work. You can use the Coordinate correction page (WIP) to view the calculated coordinates of each LED and their associated images. You can use the `Tree` page to see the tree coordinates, with the points lighting up according to the currently playing animation.

**Fixing a failed LED**

When a WS2811 LED fails, it and every LED after it along the string flicker or stay dark. The *Fix an LED* page finds which LED it is (answer a few yes/no questions about a blinking marker on the tree, or move the marker yourself), talks you through cutting it out and joining the wires either side, and then takes it out of the coordinates file, numbering the LEDs after it down. The fault is either the last working LED (it lights but doesn't pass the signal on) or the first failed one, so the page has you cut out the blinking last working LED and, optionally, the next one too (the sure fix); if you cut just one and the LEDs after the join still don't work, it has you cut out the next one as well. It can also update WLED to match: its LED count goes down, and the segments saved in its presets move (so a preset that lit every LED still does), then WLED restarts. Copies of the coordinates file (and of WLED's config and presets) are saved in `Config/CoordinateBackups` before each change, and the page can undo it.

**Known Issues**

After controling WLED's leds individually (by this app) WLED ignores it's own web UI commands (to fix reboot WLED, either physically or using it's web UI).
