import QtQuick
import QtQuick.VirtualKeyboard
import QtQuick.VirtualKeyboard.Settings

// In a file of its own, so that the login works without Qt's keyboard.
InputPanel {
    Component.onCompleted: VirtualKeyboardSettings.locale = "en_US"
}
