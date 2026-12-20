#pragma once
#include "keymap.h"

// Checked by the compiler on every ESP32 build; no test code runs on the board.
constexpr bool keymapSelfTest() {
  using namespace Keymap;
  Mapping map{};
  if (!decode("01060119032902060052004F", hexSize, map)) return false;
  char hex[hexSize + 1]{};
  encode(map, hex);
  if (hex[0] != '0' || hex[1] != '1' || hex[23] != 'F' || hex[24] != 0) return false;
  if (decode("01060119032902060052004?", hexSize, map)) return false;
  if (decode("10060119032902060052004F", hexSize, map)) return false;
  if (decode("01000119032902060052004F", hexSize, map)) return false;
  if (decode(hex, hexSize - 1, map) || decode(hex, hexSize + 1, map)) return false;
  uint8_t report[reportSize]{};
  makeReport(map, 0b000001, report);  // Ctrl+C
  if (report[0] != 1 || report[1] || report[2] != 6 || report[3]) return false;
  makeReport(map, 0b001001, report);  // Ctrl+C and Shift+C: one unique C
  if (report[0] != 3 || report[2] != 6 || report[3]) return false;
  makeReport(map, 0b000110, report);  // Ctrl+V and Ctrl+Shift+Escape
  if (report[0] != 3 || report[2] != 0x19 || report[3] != 0x29) return false;
  makeReport(map, 0b000010, report);  // Releasing Escape must also release Shift
  if (report[0] != 1 || report[2] != 0x19 || report[3]) return false;
  makeReport(map, 0, report);
  for (auto b : report) if (b) return false;
  makeReport(defaults, 0b111111, report);
  return valid(defaults) && report[0] == 0 && report[2] == 0x1E && report[7] == 0x23;
}
static_assert(keymapSelfTest(), "Keymap protocol or HID report self-test failed");
