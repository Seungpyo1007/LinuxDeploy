import QtQuick

// The screen is black before the login screen. This keeps it black for a
// moment more and lets the login screen appear out of it.
Item {
    id: boot

    // From 0, black, to 1, the login screen alone.
    property real progress: 0
    property int frames: 0
    visible: progress < 1

    Rectangle {
        anchors.fill: parent
        color: "black"
        opacity: 1 - boot.progress
    }

    NumberAnimation { id: play; target: boot; property: "progress"; from: 0; to: 1; duration: 1100; easing.type: Easing.InOutSine }

    // It waits until the screen really shows something.
    Connections {
        target: boot.Window.window
        enabled: boot.progress === 0 && !play.running
        function onFrameSwapped() {
            boot.frames += 1
            if (boot.frames === 4)
                play.start()
        }
    }
    // Never in the way of logging in, whatever happens to the above.
    Timer {
        interval: 3000
        running: boot.progress === 0
        onTriggered: if (!play.running) play.start()
    }
}
