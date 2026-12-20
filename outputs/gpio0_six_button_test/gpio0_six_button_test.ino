const uint8_t buttonPins[] = {0, 1, 3, 4, 5, 6};
const uint8_t buttonCount = sizeof(buttonPins) / sizeof(buttonPins[0]);
const unsigned long debounceDelay = 30;

struct ButtonState {
  int lastReading;
  int stableState;
  unsigned long lastDebounceTime;
};

ButtonState buttons[buttonCount];

void setup() {
  Serial.begin(115200);
  delay(500);

  for (uint8_t i = 0; i < buttonCount; i++) {
    pinMode(buttonPins[i], INPUT_PULLUP);
    buttons[i].lastReading = digitalRead(buttonPins[i]);
    buttons[i].stableState = buttons[i].lastReading;
    buttons[i].lastDebounceTime = millis();
    Serial.printf("KEY%u uses GPIO%u\n", i + 1, buttonPins[i]);
  }

  Serial.println("Six-button test ready; connect each button to GND.");
}

void loop() {
  unsigned long now = millis();

  for (uint8_t i = 0; i < buttonCount; i++) {
    int reading = digitalRead(buttonPins[i]);

    if (reading != buttons[i].lastReading) {
      buttons[i].lastDebounceTime = now;
      buttons[i].lastReading = reading;
    }

    if (now - buttons[i].lastDebounceTime > debounceDelay &&
        reading != buttons[i].stableState) {
      buttons[i].stableState = reading;
      Serial.printf("KEY%u %s\n", i + 1,
                    reading == LOW ? "PRESSED" : "RELEASED");
    }
  }
}