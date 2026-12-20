// Builds the Android 9+ mouse click and wheel helper without an Android SDK.
// Usage: node BuildMouseDex.js MiniHeroMouse.dex
const fs = require("fs");
const crypto = require("crypto");
const output = process.argv[2];
if (!output) throw new Error("Specify the output DEX path.");

const mouse = "LMiniHeroMouse;";
const props = "Landroid/view/MotionEvent$PointerProperties;";
const coords = "Landroid/view/MotionEvent$PointerCoords;";
const event = "Landroid/view/MotionEvent;";
const manager = "Landroid/hardware/input/InputManager;";
const types = [mouse, props, coords, event, manager, "[" + props, "[" + coords,
    "V", "I", "F", "J", "Z", "Ljava/lang/Object;", "Ljava/lang/System;", "Ljava/lang/Integer;",
    "Ljava/lang/String;", "[Ljava/lang/String;", "Landroid/os/SystemClock;", "Landroid/view/InputEvent;"].sort();
const methods = [
    [mouse, "main", "V", "[Ljava/lang/String;"],
    [props, "<init>", "V"],
    [coords, "<init>", "V"],
    [coords, "setAxisValue", "V", "I", "F"],
    ["Ljava/lang/Integer;", "parseInt", "I", "Ljava/lang/String;"],
    ["Landroid/os/SystemClock;", "uptimeMillis", "J"],
    ["Landroid/os/SystemClock;", "sleep", "V", "J"],
    [manager, "getInstance", manager],
    [manager, "injectInputEvent", "Z", "Landroid/view/InputEvent;", "I"],
    [event, "obtain", event, "J", "J", "I", "I", "[" + props, "[" + coords, "I", "I", "F", "F", "I", "I", "I", "I"],
    [event, "setActionButton", "V", "I"],
    ["Ljava/lang/System;", "exit", "V", "I"]
];
const fields = [[props, "toolType", "I"], [props, "id", "I"],
    ...["x", "y", "pressure", "size"].map(name => [coords, name, "F"])];
const shorty = signature => signature.map(t => t.length > 1 ? "L" : t).join("");
const protos = [...new Map(methods.map(m => [m.slice(2).join(","), m.slice(2)])).values()]
    .sort((a, b) => {
        for (let i = 0; i < Math.min(a.length, b.length); i++) {
            const difference = types.indexOf(a[i]) - types.indexOf(b[i]);
            if (difference) return difference;
        }
        return a.length - b.length;
    });
const strings = [...new Set([...types, ...methods.map(m => m[1]), ...fields.map(f => f[1]), ...protos.map(shorty)])].sort();
const str = value => strings.indexOf(value);
const type = value => types.indexOf(value);
const proto = method => protos.findIndex(p => p.join(",") === method.slice(2).join(","));
methods.sort((a, b) => type(a[0]) - type(b[0]) || str(a[1]) - str(b[1]) || proto(a) - proto(b));
fields.sort((a, b) => type(a[0]) - type(b[0]) || str(a[1]) - str(b[1]) || type(a[2]) - type(b[2]));
const method = name => methods.findIndex(m => m[1] === name);
const field = name => fields.findIndex(f => f[1] === name);

const code = [];
const emit = (...words) => code.push(...words);
const reg = (opcode, a) => opcode | (a << 8);
const pair = (opcode, a, b) => reg(opcode, a | (b << 4));
const small = (register, value) => emit(pair(0x12, register, value));
const lit = (register, value) => emit(reg(0x13, register), value);
const index = (opcode, register, value) => emit(reg(opcode, register), value);
const three = (opcode, a, b, c) => emit(reg(opcode, a), b | (c << 8));
const direct = (opcode, methodIndex, register) => emit(reg(opcode, 16), methodIndex, register);
const range = (opcode, methodIndex, start, count) => emit(reg(opcode, count), methodIndex, start);
function branch(opcode) {
    const address = code.length;
    emit(opcode, 0);
    return function resolve(target = code.length) { code[address + 1] = (target - address) & 0xffff; };
}

// Read the position and optional signed wheel count. Two arguments mean right click.
index(0x08, 0, 23);
for (const [register, argument] of [[1, 0], [2, 1]]) {
    small(3, argument);
    three(0x46, register, 0, 3);
    direct(0x71, method("parseInt"), register);
    emit(reg(0x0a, register), pair(0x82, register, register));
}
lit(21, 0);
emit(pair(0x21, 3, 0)); // array-length v3, v0
small(4, 3);
const noWheelArgument = branch(pair(0x34, 3, 4)); // if-lt
small(3, 2);
three(0x46, 3, 0, 3);
direct(0x71, method("parseInt"), 3);
emit(reg(0x0a, 21));
const nonzeroWheelArgument = branch(reg(0x39, 21));
emit(0x0e); // A zero scroll count is a no-op.
nonzeroWheelArgument();
noWheelArgument();
function newObject(className) {
    index(0x22, 3, type(className));
    direct(0x70, methods.findIndex(m => m[0] === className && m[1] === "<init>"), 3);
}
newObject(props);
small(4, 3); // TOOL_TYPE_MOUSE
emit(pair(0x59, 4, 3), field("toolType"));
small(4, 0);
emit(pair(0x59, 4, 3), field("id"));
small(5, 1);
emit(pair(0x23, 6, 5), type("[" + props));
three(0x4d, 3, 6, 4);
newObject(coords);
index(0x08, 20, 3); // Keep the pointer coordinates for AXIS_VSCROLL.
index(0x15, 10, 0x3f80); // 1.0f
for (const [name, register] of [["x", 1], ["y", 2], ["pressure", 10], ["size", 10]])
    emit(pair(0x59, register, 3), field(name));
emit(pair(0x23, 7, 5), type("[" + coords));
three(0x4d, 3, 7, 4);
range(0x77, method("uptimeMillis"), 0, 0);
emit(reg(0x0b, 0), pair(0x04, 2, 0));
range(0x77, method("getInstance"), 0, 0);
emit(reg(0x0c, 16));

// For a mouse use down, secondary-button press/release, and up.
small(8, 0);
index(0x15, 11, 0x3f80);
small(12, 0);
small(13, 0);
lit(14, 0x2002); // SOURCE_MOUSE
small(15, 0);
lit(19, 0);
const wheel = branch(reg(0x39, 21)); // if-nez
for (const [action, buttons] of [[0, 2], [11, 2], [12, 0], [1, 0]]) {
    lit(4, action);
    small(9, buttons);
    range(0x77, method("obtain"), 0, 16);
    emit(reg(0x0c, 17));
    if (action === 11 || action === 12) {
        lit(18, 2); // BUTTON_SECONDARY
        range(0x74, method("setActionButton"), 17, 2);
    }
    lit(18, 1); // WAIT_FOR_RESULT
    range(0x74, method("injectInputEvent"), 16, 3);
    emit(reg(0x0a, 18), reg(0x39, 18), 4); // If accepted, skip marking a failure.
    lit(19, 1);
}
emit(reg(0x38, 19), 5); // Exit with failure after releasing the button.
range(0x77, method("exit"), 19, 1);
emit(0x0e);

// Inject one ACTION_SCROLL per wheel notch at the requested position.
wheel();
index(0x02, 23, 21); // Save the signed count before setting the axis.
index(0x15, 22, 0x3f80); // +1.0f, up.
const positiveWheel = branch(reg(0x3b, 23)); // if-gez
index(0x15, 22, 0xbf80); // -1.0f, down.
three(0xd9, 23, 23, 0); // rsub-int/lit8: 0 - count.
positiveWheel();
lit(21, 9); // AXIS_VSCROLL
range(0x74, method("setAxisValue"), 20, 3);
lit(4, 8); // ACTION_SCROLL
small(9, 0); // No pressed buttons.
const scrollEvent = code.length;
range(0x77, method("uptimeMillis"), 0, 0);
emit(reg(0x0b, 2));
range(0x77, method("obtain"), 0, 16);
emit(reg(0x0c, 17));
lit(18, 1);
range(0x74, method("injectInputEvent"), 16, 3);
emit(reg(0x0a, 18));
const scrollFailed = branch(reg(0x38, 18)); // if-eqz
three(0xd8, 23, 23, 255); // add-int/lit8: count - 1.
const scrollDone = branch(reg(0x38, 23));
index(0x16, 20, 30); // const-wide/16: space out the notches by 30 ms.
range(0x77, method("sleep"), 20, 2);
branch(0x29)(scrollEvent); // goto/16
scrollFailed();
lit(19, 1);
range(0x77, method("exit"), 19, 1);
scrollDone();
emit(0x0e);

const dex = Buffer.alloc(8192);
let cursor = 0x70;
const u2 = value => { dex.writeUInt16LE(value, cursor); cursor += 2; };
const u4 = value => { dex.writeUInt32LE(value, cursor); cursor += 4; };
const bytes = value => { Buffer.from(value).copy(dex, cursor); cursor += value.length; };
function leb(value) {
    do {
        const chunk = value & 127;
        value >>>= 7;
        dex[cursor++] = chunk | (value ? 128 : 0);
    } while (value);
}
function align() { cursor = (cursor + 3) & ~3; }
const sections = [[0, 1, 0]];
function section(kind, count, length) {
    const offset = cursor;
    sections.push([kind, count, offset]);
    cursor += length;
    return offset;
}
const stringIds = section(1, strings.length, strings.length * 4);
const typeIds = section(2, types.length, types.length * 4);
const protoIds = section(3, protos.length, protos.length * 12);
const fieldIds = section(4, fields.length, fields.length * 8);
const methodIds = section(5, methods.length, methods.length * 8);
const classDefs = section(6, 1, 32);
const data = cursor;
const typeLists = new Map();
const listStart = cursor;
for (const p of protos) {
    const parameters = p.slice(1);
    const key = parameters.join(",");
    if (!key || typeLists.has(key)) continue;
    align();
    typeLists.set(key, cursor);
    u4(parameters.length);
    parameters.forEach(t => u2(type(t)));
}
sections.push([0x1001, typeLists.size, listStart]);
align();
const codeOffset = section(0x2001, 1, 0);
u2(24); u2(1); u2(16); u2(0); u4(0); u4(code.length);
code.forEach(u2);
const classData = section(0x2000, 1, 0);
leb(0); leb(0); leb(1); leb(0);
leb(method("main")); leb(9); leb(codeOffset);
const stringData = section(0x2002, strings.length, 0);
const stringOffsets = strings.map(value => {
    const offset = cursor;
    leb(value.length);
    bytes(Buffer.from(value, "ascii"));
    dex[cursor++] = 0;
    return offset;
});
align();
const mapOffset = section(0x1000, 1, 0);
u4(sections.length);
for (const [kind, count, offset] of sections) {
    u2(kind); u2(0); u4(count); u4(offset);
}
const size = cursor;

cursor = stringIds; stringOffsets.forEach(u4);
cursor = typeIds; types.forEach(t => u4(str(t)));
cursor = protoIds;
for (const p of protos) { u4(str(shorty(p))); u4(type(p[0])); u4(typeLists.get(p.slice(1).join(",")) || 0); }
cursor = fieldIds;
for (const [owner, name, value] of fields) { u2(type(owner)); u2(type(value)); u4(str(name)); }
cursor = methodIds;
for (const m of methods) { u2(type(m[0])); u2(proto(m)); u4(str(m[1])); }
cursor = classDefs;
u4(type(mouse)); u4(17); u4(type("Ljava/lang/Object;")); u4(0); u4(0xffffffff); u4(0); u4(classData); u4(0);

dex.write("dex\n035\0", 0, "ascii");
cursor = 32;
for (const value of [size, 0x70, 0x12345678, 0, 0, mapOffset, strings.length, stringIds,
    types.length, typeIds, protos.length, protoIds, fields.length, fieldIds, methods.length, methodIds,
    1, classDefs, size - data, data]) u4(value);
crypto.createHash("sha1").update(dex.subarray(32, size)).digest().copy(dex, 12);
let a = 1, b = 0;
for (const value of dex.subarray(12, size)) {
    a = (a + value) % 65521;
    b = (b + a) % 65521;
}
dex.writeUInt32LE(((b << 16) | a) >>> 0, 8);
fs.writeFileSync(output, dex.subarray(0, size));
