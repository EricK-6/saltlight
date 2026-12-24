# Saltlight in Unity

**Play it: https://erick-6.github.io/saltlight/unity/**

The browser game in this repository, ported to C# and Unity 6 with the Universal Render Pipeline. Same rules, same look, same sounds, built for both Mac and the web from one project.

## Open it

1. Install Unity **6000.7.1f1** with Web Build Support (Mac Build Support comes with the Mac editor).
2. Add this `unity` folder in Unity Hub and open it.
3. Open `Assets/Scenes/Saltlight.unity` and press Play.

The **Saltlight** menu builds each version and rebuilds the project setup. From a terminal:

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity
$UNITY -batchmode -quit -projectPath unity -buildTarget WebGL -executeMethod Saltlight.Editor.Builder.Web   # unity/Builds/Web
$UNITY -batchmode -quit -projectPath unity -executeMethod Saltlight.Editor.Builder.Mac                      # unity/Builds/Mac
$UNITY -batchmode -projectPath unity -runTests -testPlatform EditMode                                       # or PlayMode
```

Serve the web build over HTTP to play it: `npx vite preview --outDir unity/Builds/Web`, for example. It does not run from `file://`.

## Publish it

The site serves the web build from the `unity-web` branch, because building it on GitHub would need a Unity licence. After making a new web build, from the repository root:

```sh
git worktree add ../saltlight-web unity-web
rsync -a --delete --exclude .git unity/Builds/Web/ ../saltlight-web/
git -C ../saltlight-web add -A && git -C ../saltlight-web commit -m "chore: update the Unity web build"
git -C ../saltlight-web push origin unity-web
gh workflow run deploy.yml
```

## What it uses

| Unity technology | What it does here |
| --- | --- |
| Render graph (`FilmFeature`) | The film look: HDR bloom, ACES tone mapping and the grade, written as one URP renderer feature. |
| HLSL shaders | The sea, sky, rain, beam, creatures and all lighting. |
| Burst and the job system | Steps thousands of particles, and synthesises every sound effect and bar of music. |
| GPU instancing | Draws the whole Gloam in a few calls, each creature with its own burn and fade. |
| UI Toolkit | Every screen and the HUD, with hand-drawn elements for the rings and icons. |
| Input System | Mouse, keyboard and touch through one action map. |
| Assembly definitions | `Saltlight.Logic` holds the rules and cannot reference the engine at all. |
| Editor scripting (`ProjectSetup`) | Builds the pipeline, materials, UI panel and scene from code, so the setup can be reviewed. |

## How it is kept faithful

`Tools/golden.mjs` runs the original JavaScript rules and records what they do: 24 planned nights, ship steering, wave heights, lamp movement, prices, reefs and log entries. The EditMode tests then check the C# against that recording. After changing the rules in `src/logic`, refresh it from the repository root with `node unity/Tools/golden.mjs`.

The PlayMode tests load the real scene and play it with a simple bot: a full night, a dawn with shopping, the Maw, losing, and trying again.

## Where things are

- `Assets/Scripts/Logic`: the rules, with no engine code.
- `Assets/Scripts/Game`: everything else. `SaltlightApp.cs` starts the game and runs each frame; `Game*.cs` is the state machine.
- `Assets/Shaders`, `Assets/UI`, `Assets/Editor`, `Assets/Tests`: as named.

Positions in the rules keep the original's axes, where north is -z. Unity's z points the other way, so `Sea.ToUnity` converts at the edge.

## Fonts

Crimson Text, under the [SIL Open Font License](Assets/Fonts/OFL.txt). It replaces Iowan Old Style, which only ships with Apple systems.
