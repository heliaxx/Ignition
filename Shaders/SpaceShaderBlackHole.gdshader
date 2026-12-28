shader_type sky;

// The black hole costs about 0.2 ms even when switched off, so only skies that show one compile it.
// Its TIME use makes Godot's automatic sky mode re-render the reflection cubemap every frame, so
// skies using this shader set their Sky to incremental: the cubemap pass never changes over time.
#define BLACK_HOLE
#include "res://Shaders/SpaceSky.gdshaderinc"
