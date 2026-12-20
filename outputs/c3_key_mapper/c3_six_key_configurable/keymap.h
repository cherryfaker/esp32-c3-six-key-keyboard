#pragma once
#include <stddef.h>
#include <stdint.h>

namespace Keymap {
constexpr size_t count = 6;
constexpr size_t hexSize = count * 4;
constexpr size_t reportSize = 8;
struct Entry { uint8_t modifiers; uint8_t usage; };
struct Mapping { Entry keys[count]; };
static_assert(sizeof(Mapping) == count * 2);
constexpr Mapping defaults{{{0, 0x1E}, {0, 0x1F}, {0, 0x20}, {0, 0x21}, {0, 0x22}, {0, 0x23}}};

constexpr bool valid(const Mapping &m) {
  for (auto key : m.keys) {
    if (key.modifiers > 0x0F || key.usage < 0x04 || key.usage > 0x65) return false;
  }
  return true;
}
constexpr int digit(char ch) {
  if (ch >= '0' && ch <= '9') return ch - '0';
  if (ch >= 'A' && ch <= 'F') return ch - 'A' + 10;
  if (ch >= 'a' && ch <= 'f') return ch - 'a' + 10;
  return -1;
}
constexpr bool decode(const char *hex, size_t length, Mapping &out) {
  if (length != hexSize) return false;
  Mapping m{};
  for (size_t i = 0; i < count; ++i) {
    const int a = digit(hex[4*i]), b = digit(hex[4*i+1]);
    const int c = digit(hex[4*i+2]), d = digit(hex[4*i+3]);
    if (a < 0 || b < 0 || c < 0 || d < 0) return false;
    m.keys[i] = {static_cast<uint8_t>(16*a+b), static_cast<uint8_t>(16*c+d)};
  }
  if (!valid(m)) return false;
  out = m;
  return true;
}
constexpr void encode(const Mapping &m, char (&hex)[hexSize + 1]) {
  constexpr char digits[] = "0123456789ABCDEF";
  for (size_t i = 0; i < count; ++i) {
    const auto k = m.keys[i];
    hex[4*i] = digits[k.modifiers >> 4]; hex[4*i+1] = digits[k.modifiers & 15];
    hex[4*i+2] = digits[k.usage >> 4];    hex[4*i+3] = digits[k.usage & 15];
  }
  hex[hexSize] = 0;
}
constexpr void makeReport(const Mapping &m, uint8_t pressedMask, uint8_t (&report)[reportSize]) {
  for (auto &b : report) b = 0;
  size_t end = 2;
  for (size_t i = 0; i < count; ++i) {
    if (!(pressedMask & (1u << i))) continue;
    const auto key = m.keys[i];
    report[0] |= key.modifiers;
    size_t pos = 2;
    while (pos < end && report[pos] != key.usage) ++pos;
    if (pos == end) report[end++] = key.usage;
  }
}
}  // namespace Keymap
