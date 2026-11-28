using System;

namespace Quarantine
{
    /// <summary>Step 28 cutscenes: the intro (INTRO.FLI) and the ending (END.FLI, story stills, ending text, CRED1-4), all
    /// read from the player's data at run time. Stub from the step 28 contract: the cutscene lane fills it in. Each call
    /// plays (skippable) and then invokes <paramref name="done"/>; with no game data it calls <paramref name="done"/> at once.</summary>
    public static class Cutscene
    {
        public static void PlayIntro(Action done) => done?.Invoke();
        public static void PlayEnding(Action done) => done?.Invoke();
    }
}
