# Animation Framework

Character animation on the Playables API for Unity 6: an Animator controller underneath for locomotion, and authored one-shots, poses and controller overrides on top, all stepped from your own code, so playback is deterministic and awaitable.

It comes as three assemblies that can be used on their own:

| Assembly | What it is | References |
|---|---|---|
| `Hobbitowo.Animation` | `PlayableRunner` and its sequencer, `AnimationWrapper` assets with modules, controller overrides, root-motion warping, springs, curves | WeightedMasks, Inspector, UniTask |
| `Hobbitowo.WeightedMasks` | `WeightedAvatarMask` (a weight per body region or muscle instead of on/off) and the Burst `WeightedLayerMixer` that applies it, a drop-in for Unity's layer mixer on humanoids | Burst, Mathematics |
| `Hobbitowo.IK` | `IKRig` and its solvers: `TwoBoneIK`, `AimIK`, `LookIK`, `BodyPullIK`, `FootPlacementIK` | Mathematics |

Editor assemblies add the **Animation Preview** window (**Window > Hobbitowo > Animation > Animation Preview**), curve editing for wrappers and the weighted mask inspector.

## Installation

Requires Unity 6000.0 or newer.

In **Window > Package Manager**, choose **+ > Install package from git URL** and add these in order (Unity can't fetch git dependencies by itself):

1. UniTask:
   ```
   https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask
   ```
2. Inspector:
   ```
   https://github.com/HobbitOfHobbiton/com.hobbitowo.inspector.git#v0.1.0
   ```
3. Animation Framework:
   ```
   https://github.com/HobbitOfHobbiton/com.hobbitowo.animation-framework.git#v0.1.0
   ```

## Playing animations

A character fills in a `PlayableRunnerContext`, builds a `PlayableRunner` from it and steps it once a frame:

```csharp
_runner = new PlayableRunner(new PlayableRunnerContext
{
    Name = name,
    Animator = animator,
    DefaultController = locomotion,
    SequencerSettings = sequencerSettings,
    OwnerToken = destroyCancellationToken,
});

private void Update() => _runner.UpdateGraph(Time.deltaTime);
private void OnDestroy() => _runner.Destroy();

public async UniTask Reload()
{
    await _runner.PlayAnimation(reloadWrapper); // resumes when the wrapper's run ends
}
```

- **One-shots** (`PlayAnimation`) play as *voices* over the controller, crossfading into each other; the awaitable completes when the run ends, or when it is replaced or stopped.
- **Pose layer** (`PlayPoseLayer`) holds one clip under the voices, such as an item's idle grip.
- **Controller overrides** (`PlayBottomOverride`) fade another controller in over the default one. Set controller parameters through the runner (`SetFloat`, `SetBool`…) so every override receives them.
- **`AnimationWrapper`** assets carry the clip (optional: a curves-only wrapper just has a length), its layer settings and masks, blend curves, events, and **modules**: plain classes embedded in the asset that are sampled as functions of progress (blend out early, drive curves on registered targets, hit windows, prop visibility).

Rules worth knowing:

- Nothing advances on its own: playback moves only in `UpdateGraph(deltaTime)`, so the same series of deltas gives the same result.
- Completions are signalled at the end of the runner call that caused them, once the runner is consistent again, so a continuation may play or stop animations right away. Cancelling `OwnerToken` completes every awaited run, so after an `await`, check that the character still exists before touching it.
- Never put a Unity layer mixer with a Root-off `AvatarMask` upstream of a job (such as `WeightedLayerMixer`): its layer becomes invisible to the job.

## IK

Solvers never run on their own: add them to an `IKRig`, which solves them in its authored order after animation (`LateUpdate`) or when you call it (`Manual`). Solvers that move bones rely on animation resetting them every frame. The math (`IKMath`) is plain `float3`/`quaternion` and has no Unity component dependency.

## Samples

Import them from the package's **Samples** tab in the Package Manager. **Import Shared Content first**: every other sample uses its mannequin and materials. The samples are made for URP; on another render pipeline, assign your own materials.

- **Playable Runner**: one character on the runner, driven by on-screen buttons: speed for the locomotion controller, awaited one-shots and a combo, a held pose layer, a crouch controller override.
- **Weighted Masks**: three jogging characters with an upper-body overlay, mixed by Unity's `AvatarMask`, by the weighted mixer's Upper Body preset (which matches it) and by a weighted ramp. Edit the mask asset in Play mode.
- **IK**: an `IKRig` built at runtime from a humanoid Animator: a look and a reaching arm that leans the body after a moving target, and foot placement on a step.
- **Root Motion Warp**: roll, dash and climb clips landing on chosen targets via `RootMotionWarp`, with a toggle to compare plain root motion.

The mannequin and its animations are [Quaternius](https://quaternius.com)' Universal Animation Library (CC0), trimmed to the clips the samples use.

## Tests

The tests run in Play Mode. To see them in the Test Runner, add the package to `testables` in your project's `Packages/manifest.json`:

```json
"testables": ["com.hobbitowo.animation-framework"]
```

## License

[Apache-2.0](LICENSE). Contains third-party code under its own licence: see [Third Party Notices](Third%20Party%20Notices.md).
