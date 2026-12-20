const int buttonPin = 0;

int lastReading = HIGH;
int stableState = HIGH;
unsigned long lastDebounceTime = 0;
const unsigned long debounceDelay = 30;

void setup() {
  Serial.begin(115200);
  pinMode(buttonPin, INPUT_PULLUP);
  delay(500);
  Serial.println("GPIO0 button test ready");
  Serial.println("Press the button to GND");
}

void loop() {
  int reading = digitalRead(buttonPin);
  if (reading != lastReading) {
    lastDebounceTime = millis();
    lastReading = reading;
  }
  if (millis() - lastDebounceTime > debounceDelay && reading != stableState) {
    stableState = reading;
    Serial.println(stableState == LOW ? "PRESSED" : "RELEASED");
  }
}
