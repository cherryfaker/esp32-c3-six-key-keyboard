#pragma once
#include "keymap.h"

namespace PowerSettings {
constexpr uint16_t maxMinutes = 120;
constexpr size_t hexSize = 8;
enum LedMode : uint8_t { NotConfigured, ActiveLow, ActiveHigh, AddressableRgb };
struct Options {
  uint8_t ledMode = NotConfigured;
  uint8_t ledOn = 0;
  uint16_t idleMinutes = 0;
};

constexpr bool valid(const Options &o) {
  return o.ledMode <= AddressableRgb && o.ledOn <= 1
      && (o.ledMode != NotConfigured || !o.ledOn) && o.idleMinutes <= maxMinutes;
}
constexpr bool decode(const char *hex, size_t length, Options &out) {
  if (length != hexSize) return false;
  uint16_t values[3]{};
  for (size_t i = 0; i < length; ++i) {
    const int d = Keymap::digit(hex[i]);
    if (d < 0) return false;
    const auto field = i < 2 ? 0 : i < 4 ? 1 : 2;
    values[field] = (values[field] << 4) | d;
  }
  const Options next{static_cast<uint8_t>(values[0]), static_cast<uint8_t>(values[1]), values[2]};
  if (!valid(next)) return false;
  out = next;
  return true;
}
constexpr bool due(const Options &o, uint32_t now, uint32_t lastActivity, bool anyKeyDown) {
  return o.idleMinutes && !anyKeyDown && (now - lastActivity >= uint32_t(o.idleMinutes) * 60000u);
}
constexpr bool test() {
  Options o{};
  if (due(o, 3600000, 0, false) || !decode("03010078", 8, o) || o.ledMode != AddressableRgb || o.idleMinutes != 120) return false;
  if (decode("00010000", 8, o) || decode("04000000", 8, o) || decode("01020000", 8, o) || decode("01000079", 8, o)
      || decode("0100000?", 8, o) || decode("0100000", 7, o) || o.idleMinutes != 120) return false;
  if (!decode("01000001", 8, o)) return false;
  return !due(o, 59999, 0, false) && due(o, 60000, 0, false) && !due(o, 60000, 0, true)
      && due(o, 30000, UINT32_MAX - 29999u, false);
}
static_assert(test(), "Power settings validation and idle timing failed");
}  // namespace PowerSettings
