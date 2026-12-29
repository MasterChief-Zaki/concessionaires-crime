// Writes a block of lettering line by line, in the direction it is read.
shader_type canvas_item;

uniform float written : hint_range(0.0, 1.0) = 1.0;
uniform float lines = 1.0;
uniform float line_height = 30.0;
uniform float width = 600.0;
uniform bool from_right = false;

const float WET = 34.0;

varying vec2 at;

void vertex() {
	at = VERTEX;
}

void fragment() {
	float row = floor(clamp(at.y / line_height, 0.0, lines - 1.0));
	float along = from_right ? width - at.x : at.x;
	float pen = (written * lines - row) * (width + WET);
	COLOR.a *= 1.0 - smoothstep(pen - WET, pen, along);
}
