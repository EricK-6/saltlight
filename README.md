# Saltlight

A 3D browser game. You keep a lighthouse on a storm-wrecked rock. Steer the beam to guide ships home past the reefs, burn back the Gloam that rises from the sea, and keep the flame alive until dawn. Each dawn you spend the salt that saved ships pay on the tower. Every fifth night something larger comes.

**Play it in your browser:**

- Original, in JavaScript and Three.js: https://erick-6.github.io/saltlight/
- Unity port, in C#: https://erick-6.github.io/saltlight/unity/

![Saltlight: a lighthouse in a night storm, its beam sweeping the sea](public/og.jpg)

Everything is generated in code: the sea, sky, lightning, tower, creatures and the whole soundtrack. There are no asset files.

## Play

| Input | Action |
| --- | --- |
| Move the mouse | Turn the lamp. The pool of light follows, with the weight of brass gears. |
| Hold left click | Focus: a narrow beam that burns twice as hot, until it overheats. |
| Space or right click | Fire a flare where you aim. It burns everything near it and lights the water for ships. |
| F or middle click | Foghorn, once bought: drives the Gloam back and calls lost ships. |
| Esc or P | Pause. |
| M | Mute. |

On a touch screen, drag to turn the lamp and use the Flare, Focus and Horn buttons.

Ships steer for the harbour only while they can see. In the dark they lose their bearing and drift onto the rocks. Wisps hunt ships and drag them under, flickers dodge the beam, and brutes wade straight for the tower and heal in the dark.

## Run it

```sh
npm install
npm run dev      # http://localhost:5173
npm test         # game rules: aiming, heat, night plans, upgrades, steering, saved runs
npm run build    # dist/index.html, one self-contained file that also runs from file://
```

It needs a browser with WebGL 2 (current Chrome, Edge, Firefox or Safari).

## Where things are

- `src/logic/`: the rules as pure functions, covered by `test/logic.test.js`. Covers the beam, heat, the night director, upgrades, ship steering, reefs, waves and saved-run checks.
- `src/world/`: the ocean, sky and lightning, rain, island and reefs (custom shaders).
- `src/actors/`: ships, the Gloam and the Maw.
- `src/fx/`: the beam, flares, particles and post-processing.
- `src/game.js`: the state machine for nights, dawns, spawning, scoring and the shop.
- `src/audio.js`: the procedural WebAudio soundtrack and sound effects.
- `src/main.js`: boot, render loop, settings and adaptive resolution.

## Unity version

[`unity/`](unity/README.md) holds a port of the game to C# and Unity 6, built for Mac and the web. Its tests check the C# rules against recordings of the JavaScript ones.

## License

[MIT](LICENSE)
