#include <Arduino.h>
#include <BLEDevice.h>
#include <BLEHIDDevice.h>
#include <BLESecurity.h>
#include <Preferences.h>
#include "keymap.h"
#include "keymap_selftest.h"
#include <atomic>
#include <cstring>

namespace {
constexpr char deviceName[] = "C3 Six Keys";
constexpr uint8_t pins[] = {0, 1, 3, 4, 5, 6};
constexpr size_t keyCount = sizeof(pins);
constexpr uint32_t debounceMs = 30;
constexpr uint8_t reportId = 1;
constexpr uint16_t keyboardAppearance = 0x03C1;
static_assert(keyCount == Keymap::count);

struct KeyState {
  bool rawPressed;
  bool stablePressed;
  uint32_t changedAt;
};
KeyState keys[keyCount]{};

Keymap::Mapping bindings = Keymap::defaults;
constexpr char storageKey[] = "map-v1";
Preferences preferences;
bool storageReady = false;

void loadBindings() {
  storageReady = preferences.begin("c3-keys", false);
  if (!storageReady || !preferences.isKey(storageKey)) return;
  Keymap::Mapping stored{};
  if (preferences.getBytesLength(storageKey) == sizeof(stored)
      && preferences.getBytes(storageKey, &stored, sizeof(stored)) == sizeof(stored)
      && Keymap::valid(stored)) {
    bindings = stored;
  } else {
    Serial.println("Invalid saved keymap; using defaults");
  }
}

void sendBindings() {
  char hex[Keymap::hexSize + 1]{};
  Keymap::encode(bindings, hex);
  Serial.printf("C3K1 MAP %s\n", hex);
}

void handleCommand(const char *line, size_t length, bool anyKeyDown) {
  const char setPrefix[] = "C3K1 SET ";
  if (length == 8 && memcmp(line, "C3K1 GET", 8) == 0) {
    sendBindings();
  } else if (length >= sizeof(setPrefix)-1 && memcmp(line, setPrefix, sizeof(setPrefix)-1) == 0) {
    constexpr size_t prefixLength = sizeof(setPrefix) - 1;
    Keymap::Mapping next{};
    if (!Keymap::decode(line + prefixLength, length - prefixLength, next)) {
      Serial.println("C3K1 ERR FORMAT");
    } else if (anyKeyDown) {
      Serial.println("C3K1 ERR HELD");
    } else if (!storageReady || preferences.putBytes(storageKey, &next, sizeof(next)) != sizeof(next)) {
      Serial.println("C3K1 ERR STORAGE");
    } else {
      bindings = next;
      sendBindings();
    }
  }
}

void pollConfig(bool anyKeyDown) {
  static char line[48];
  static size_t length = 0;
  static bool discard = false;
  // Limit work per pass so a noisy serial port cannot starve key scanning.
  for (int budget = 48; budget > 0 && Serial.available(); --budget) {
    const int c = Serial.read();
    if (c < 0) break;
    if (c == '\n') {
      if (!discard) {
        if (length && line[length-1] == '\r') --length;
        handleCommand(line, length, anyKeyDown);
      }
      length = 0;
      discard = false;
    } else if (length < sizeof(line) && !discard) {
      line[length++] = static_cast<char>(c);
    } else {
      discard = true;
    }
  }
}

// Report ID is in the GATT Report Reference, not in the notification payload.
uint8_t reportMap[] = {
  0x05, 0x01, 0x09, 0x06, 0xA1, 0x01, 0x85, reportId,
  0x05, 0x07, 0x19, 0xE0, 0x29, 0xE7, 0x15, 0x00, 0x25, 0x01,
  0x75, 0x01, 0x95, 0x08, 0x81, 0x02,  // Modifier byte
  0x75, 0x08, 0x95, 0x01, 0x81, 0x01,  // Reserved byte
  0x75, 0x01, 0x95, 0x05, 0x05, 0x08, 0x19, 0x01, 0x29, 0x05,
  0x91, 0x02, 0x75, 0x03, 0x95, 0x01, 0x91, 0x01,  // Host LED output byte
  0x05, 0x07, 0x19, 0x00, 0x29, 0x65, 0x15, 0x00, 0x25, 0x65,
  0x75, 0x08, 0x95, 0x06, 0x81, 0x00,  // Six key usage slots
  0xC0
};

BLECharacteristic *input = nullptr;
std::atomic<bool> encrypted{false};
std::atomic<bool> subscribed{false};

class ConnectionEvents : public BLEServerCallbacks {
  void onConnect(BLEServer *) override { Serial.println("BLE connected"); }
  void onDisconnect(BLEServer *) override {
    encrypted.store(false);
    subscribed.store(false);
    Serial.println("BLE disconnected");
  }
} connectionEvents;

// ESP32-C3 in the installed Arduino-ESP32 3.3.12 core runs NimBLE.
class SecurityEvents : public BLESecurityCallbacks {
  void onAuthenticationComplete(ble_gap_conn_desc *desc, int status) override {
    const bool ok = status == 0 && desc && desc->sec_state.encrypted;
    encrypted.store(ok);
    Serial.printf("BLE encryption %s (status %d)\n", ok ? "ready" : "failed", status);
  }
} securityEvents;

class InputEvents : public BLECharacteristicCallbacks {
  void onSubscribe(BLECharacteristic *, ble_gap_conn_desc *, uint16_t flags) override {
    subscribed.store((flags & 1) != 0);  // Client enabled notifications
  }
} inputEvents;
}  // namespace

void setup() {
  Serial.begin(115200);
  delay(350);
  for (size_t i = 0; i < keyCount; ++i) {
    pinMode(pins[i], INPUT_PULLUP);
    const bool pressed = digitalRead(pins[i]) == LOW;
    keys[i] = {pressed, pressed, millis()};
  }

  loadBindings();
  if (!BLEDevice::init(deviceName)) {
    Serial.println("BLE initialization failed");
    return;
  }
  BLESecurity::setCapability(ESP_IO_CAP_NONE);
  BLESecurity::setInitEncryptionKey();
  BLESecurity::setRespEncryptionKey();
  BLESecurity::setAuthenticationMode(true, false, true);
  BLEDevice::setSecurityCallbacks(&securityEvents);

  auto *server = BLEDevice::createServer();
  server->setCallbacks(&connectionEvents);
  server->advertiseOnDisconnect(true);
  auto *hid = new BLEHIDDevice(server);
  hid->manufacturer()->setValue("DIY Keyboard");
  hid->pnp(0x01, 0xFFFF, 0x0001, 0x0100);  // Development/test identifier
  hid->hidInfo(0x00, 0x02);  // Normally connectable; no remote wake claim
  hid->reportMap(reportMap, sizeof(reportMap));
  input = hid->inputReport(reportId);
  input->setCallbacks(&inputEvents);
  uint8_t emptyReport[8]{};
  input->setValue(emptyReport, sizeof(emptyReport));
  uint8_t ledsOff = 0;
  hid->outputReport(reportId)->setValue(&ledsOff, 1);
  hid->startServices();
  hid->setBatteryLevel(100);  // Placeholder for USB power; no battery sensor

  auto *advertising = BLEDevice::getAdvertising();
  advertising->setAppearance(keyboardAppearance);
  advertising->addServiceUUID(hid->hidService()->getUUID());
  advertising->setScanResponse(true);
  if (advertising->start()) {
    Serial.printf("BLE keyboard advertising: %s\n", deviceName);
  } else {
    Serial.println("BLE advertising failed");
  }
}

void loop() {
  const uint32_t now = millis();
  uint8_t pressedMask = 0;
  bool anyKeyDown = false;
  for (size_t i = 0; i < keyCount; ++i) {
    auto &key = keys[i];
    const bool pressed = digitalRead(pins[i]) == LOW;
    if (pressed != key.rawPressed) {
      key.rawPressed = pressed;
      key.changedAt = now;
    }
    if (now - key.changedAt >= debounceMs && key.stablePressed != key.rawPressed) {
      key.stablePressed = key.rawPressed;
      Serial.printf("KEY%u %s\n", static_cast<unsigned>(i + 1), key.stablePressed ? "PRESSED" : "RELEASED");
    }
    anyKeyDown |= key.rawPressed || key.stablePressed;
    if (key.stablePressed) pressedMask |= 1u << i;
  }
  uint8_t report[Keymap::reportSize]{};
  Keymap::makeReport(bindings, pressedMask, report);

  static bool armed = false;
  static uint8_t lastReport[sizeof(report)]{};
  if (!input || !encrypted.load() || !subscribed.load()) {
    if (armed && input) {
      uint8_t emptyReport[sizeof(report)]{};
      input->setValue(emptyReport, sizeof(emptyReport));
    }
    armed = false;
  } else if (!armed) {
    // Do not replay a key held while pairing or reconnecting.
    if (!anyKeyDown) {
      armed = true;
      memset(lastReport, 0, sizeof(lastReport));
      input->setValue(report, sizeof(report));
      input->notify();
      Serial.println("BLE keyboard ready for key presses");
    }
  } else if (memcmp(report, lastReport, sizeof(report)) != 0) {
    input->setValue(report, sizeof(report));
    input->notify();
    memcpy(lastReport, report, sizeof(report));
  }
  pollConfig(anyKeyDown);
  delay(2);
}
