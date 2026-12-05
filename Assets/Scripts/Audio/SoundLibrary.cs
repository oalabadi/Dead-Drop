using UnityEngine;

// Every clip in Assets/Sounds, filled in by the editor (Tools > Dead Drop > Relink Sounds runs on
// its own whenever something in that folder changes). Lives at Resources/SoundLibrary.
public class SoundLibrary : ScriptableObject
{
    public AudioClip[] clips = new AudioClip[0];
}
