# LookAtContainer and the soft target

NPCs are given the ability to track the players position. The way i want to do it is by setting `Character->SoftTargetId` because this replaces the manual hooks i used before which modified the `LookAtContainer` directely and then hooking the reset method to stop it from invalidating the target. Hooks .. Hooks everywhere.

## Why this text?

After observing some concerning discussions about the soft target and how the game uses it in the dalamud discord, I did a short investigation of the system for my use case.

The path for actors on the client object table appears to be safe. If i am using the field directly (not the setter), then there should be no sideeffects at all and it is enough to let the look-at container do its thing.
The setter would be safe too because the checks in the chain (at its core!) require the actor to be targetable. The setter could take an additional path during duty recorder playback because it also syncs the `TargetSystem` for the replay's perspective character (`TargetSystem+0xA0`; ClientStructs names it `IdleCamTarget`?), and that sync ends in the `TargetSystem` change notification ... which sends the target to the server. If that package is actually send (which would make no sense because its a replay) is unknown to me.

Anyway: our actors will never be the local character and never be targetable. But why risk it when we just can set the field and be done with it.

## The setter

`<IsLocalPlayer>(GameObject* obj, bool respectReplay, bool includeGPoseClone)` decompiled from `(longlong param_1, char param_2, char param_3)`.

```c
void Character::SetSoftTargetId(Character *this, GameObjectId id) {
  if (!<IsLocalPlayer>(this, 1, 0)) {
    if (this->TargetId == id) id = 0xe0000000;
    this->SoftTargetId = id;
    if ((ContentsReplayManager.PlaybackControls & InPlayback) != 0 && *(TargetSystem+0xA0) == this) {
      if (TargetSystem::GetSoftTargetObjectId(&TargetSystem_Instance) != this->SoftTargetId)
        <TargetSystem_SetSoftTargetById>(&TargetSystem_Instance);
    }
  }
}
```

## Readers

### Character.GetSoftTargetId

Only the local player answers from `TargetSystem`, anyone else returns the field. `<IsLocalPlayer>` compares against `Control.LocalPlayer` .. lucky us.

```c
GameObjectId Character::GetSoftTargetId(Character *this) {
  if (<IsLocalPlayer>(this, 1, 0))
    return TargetSystem::GetSoftTargetObjectId(&TargetSystem_Instance);
  return this->SoftTargetId;
}
```

### LookAtContainer.UpdateLookAt

Run each frame from `GameObjectManager.UpdateLookAt`. Its target lookup only asks `TargetSystem` for the local player; NPCs of type PC (1) and BattleNpc (2) use the characters own ids, and everything else falls through to the behaviour container, which our actors never fill.

```c
GameObjectId <LookAtContainer_ResolveTarget>(LookAtContainer *this) {
  if (!<IsLocalPlayer>(this->Owner, 1, 0)) {
    if (this->Owner->GetObjectKind() == 1) {
      if (!<lookAtSuppressed>(this->Owner)) {
        id = Character::GetSoftTargetId(this->Owner);
        if (id != 0xe0000000) return id;
        return Character::GetTargetId(this->Owner);
      }
    } else if (this->Owner->GetObjectKind() == 2) {      
      id = Character::GetSoftTargetId(this->Owner);
      if (id != 0xe0000000) return id;
      id = Character::GetTargetId(this->Owner);
      if (id != 0xe0000000) return id;
    }
  } else if (!<lookAtSuppressed>(this->Owner)) {
    return TargetSystem::GetTargetObjectId2(&TargetSystem_Instance);
  }
  return <BehaviourContainer_GetTarget>(this->Owner + 0x1cf0);
}
```

`UpdateLookAt` then resolves that id against the local object table and hands it to the characters own `CharacterLookAtController` as a target param, which then drives the head tracking. Nothing on that path sends or queues a packet.

```c
target = GameObjectManager::ObjectArrays::GetObjectByGameObjectId(&objects, id);
param.vtbl = &CharacterLookAtTargetParam;
param.Type = 1;
param.TargetId = target->GetGameObjectId();
<CharacterLookAtController_SetParam>(&this->Controller, &param, slot, 0);
```

### UI3DModule.UpdateGameObjects

Reads only the soft target of the local player, or of the duty recorder perspective character (`TargetSystem+0xA0`).

```c
player = <GetLocalOrReplayPerspectiveCharacter>(1);
softTarget = Character::GetSoftTargetId(player);
```

### TargetSystem

Only in duty recorder mode (target mode 5), selecting a character makes it the replays perspective character, and the game takes over that character's `TargetId` and `SoftTargetId` as the
`TargetSystem` hard and soft target. Normal targeting never reads a characters `SoftTargetId`. Both setters can end in the target change notification that sends the target to the server, so this is the only reader that is somewhat network adjacent.

```c
if (<CurrentTargetMode>(this) == 5 /* ContentsReplay */) {
  if (*(this+0xA0) != selected && <CanSelect>(...)) {
    *(this+0xA0) = selected;
    chara = GameObject::GetAsCharacter(selected);
    <TargetSystem_SetHardTargetById>(this, Character::GetTargetId(chara), 1);
    <TargetSystem_SetSoftTargetById>(this, Character::GetSoftTargetId(chara));
    ...
  }
}
```

It is the only writer of `TargetSystem+0xA0` - that is also the part that would require targetable characters to switch perspektive and execute the 'dangerous' path.

Ah, and honorable mention to `CharacterSetupContainer.CopyFromCharacter`, which probably also copies the targets.

## Targetable Emotes

Emotes like `Dote` (the heart thingy that has a build-in aim bot) are meant to fly to your target. Targeting can be scary as outlined above, so lets check:

```c
// EmoteController::PlayEmote(EmoteController* this, uint emoteId, PlayEmoteOption* options)
//   -> <EmoteController_StartEmote>(EmoteController* this, uint emoteId, PlayEmoteOption* options, FindChairInfo* chair)
//     -> <IsLocalPlayer>(GameObject* obj, bool respectReplay, bool includeGPoseClone)
// EmoteController::PlayEmote(EmoteController* this, uint emoteId, PlayEmoteOption* options)
//   -> <EmoteController_StartEmote>(EmoteController* this, uint emoteId, PlayEmoteOption* options, FindChairInfo* chair)
//     -> <EmoteController_PlayEmoteTimeline>(EmoteController* this, uint emoteId, Emote* row, bool skipIfPlaying, bool disableSitDown, GameObjectId target)
// <FarEmoteVariants> is a constant table of four entries (emote, far emote, distance), read only in <EmoteController_StartEmote>.
if (id != 0xe0000000) {
  if (!<IsLocalPlayer>(this->OwnerObject, 1))
    Character::SetSoftTargetId(this->OwnerObject, id);
  target = GameObjectManager::ObjectArrays::GetObjectByGameObjectId(&objects, id);
}
for (entry : <FarEmoteVariants>) {   // Snowball, Dote, Splash ... 
  if (entry.EmoteId == emoteId) {
    if (target != 0 && GameObject::DistanceBetweenHitboxesXZ(this->OwnerObject, target) > entry.Distance)
      emoteId = entry.FarEmoteId;    // Dote 146 becomes 147 beyond 15 yalms
    break;
  }
}
<EmoteController_PlayEmoteTimeline>(this, emoteId, row, 0, options->DisableSitDownAnimation, id);
```
The setters only way to the server is through the duty recorder - we checked that already, no issues there. The rest of the emote start leaves the target alone, as long as we keep `PlayEmoteOption.Flags = 1`. `0x01` skips the chat log message ("X dotes on you").

As a side note: Turns out i was using PlayEmote wrong. I assumed `TargetId == 0` would equal `none` but the value for no target is actually 0xe0000000 - the same (oh wonder) we are using to clear the softtarget.

### The emote timeline

`<EmoteController_PlayEmoteTimeline>` puts the target into the timeline parameters and plays the emote through `TimelineContainer::PlayActionTimeline`. On the way down the sequencer, it turns the id into an object index and stores it on the scheduler timeline, where the timeline keys read it back.

There are some intermittend functions that do a few calculations which take the height offset and sound volume into account, nothing that would be considered dangerous. Then there is a resolver of which one of its handlers works with the action effect key. That key applies the effects the server announced for an action at the moment its timeline gets there and, thats the point, for every target of the timeline. The code that applies a hit can reach `GameMain::ExecuteCommand` which might have sideeffects. But not to worry, it gets short circuted by the global sequence of the action, which the key hands over along with the target. The emote path writes a zero for the global sequence, whether there is a target or not:

```c
// EmoteController::PlayEmote(EmoteController* this, uint emoteId, PlayEmoteOption* options)
//   -> <EmoteController_StartEmote>(EmoteController* this, uint emoteId, PlayEmoteOption* options, FindChairInfo* chair)
//     -> <EmoteController_PlayEmoteTimeline>(EmoteController* this, uint emoteId, Emote* row, bool skipIfPlaying, bool disableSitDown, GameObjectId target)
params.TargetId = target;   // +0x38
params[0x40] = 0;           // global sequence

// ActionEffectHandler::ApplyAllTargetEffects(ActionEffectHandler* this, uint globalSequence, byte targetIndex)
if (globalSequence == 0) return;
```

## Turning toward the target
To ensure that the actor which executes the emote faces the correct way, we have two options: turning it ourselves or telling the game to turn it for us. Telling the game to do it is straightforward as this is controlled by bit 2 of `PlayEmoteOption.Flags`. Setting it executes the following branch 
```c
// EmoteController::PlayEmote(EmoteController* this, uint emoteId, PlayEmoteOption* options)
//   -> <EmoteController_StartEmote>(EmoteController* this, uint emoteId, PlayEmoteOption* options, FindChairInfo* chair)
if ((options->Flags & 4) != 0 && row->Unknown5 && target != 0) {
  // skipped for the actor itself and (mostly) for its own minion
  // also skipped for emote mode 3 or 11 when the emote mode has the Camera flag
  delta = target->Position - owner->Position;   // no turn at distance 0
  if (owner->MoveController.Mode in 1..3)   // mode 1 is flying, 2 and 3 are unverified
    <MoveController_StartModeTurn>(...);
  else
    <Character_TurnTo>(owner, &owner->Position, atan2(delta.X, delta.Z), &params);
}
```
