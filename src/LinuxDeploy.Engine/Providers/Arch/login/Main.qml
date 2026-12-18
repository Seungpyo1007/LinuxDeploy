import QtQuick
import QtQuick.Shapes

// The login screen. Sizes are for a screen 800 dots high, like the pictures
// of the boot menu, and grow with the screen.
Rectangle {
    id: root

    width: 1280
    height: 800
    color: "black"

    readonly property real s: Math.min(height / 800, width / 760)
    readonly property string language: Qt.locale().name.substring(0, 2)
    readonly property var words: ({
        ko: { password: "암호", wrong: "암호가 맞지 않아요", caps: "Caps Lock이 켜져 있어요", sleep: "절전", restart: "재시동", off: "시스템 종료",
              keyboard: "화면 키보드", date: "M월 d일 dddd" },
        ja: { password: "パスワード", wrong: "パスワードが違います", caps: "Caps Lock がオンです", sleep: "スリープ", restart: "再起動", off: "システム終了",
              keyboard: "画面キーボード", date: "M月d日 dddd" }
    })[language] || { password: "Password", wrong: "Wrong password", caps: "Caps Lock is on", sleep: "Sleep", restart: "Restart", off: "Shut Down",
                      keyboard: "On-screen keyboard", date: "dddd, MMMM d" }

    property int person: Math.max(userModel.lastIndex, 0)
    property int session: Math.max(sessionModel.lastIndex, 0)
    property bool busy: false
    property string message: ""

    function login() {
        if (busy || password.text.length === 0)
            return
        busy = true
        message = ""
        sddm.login(people.itemAt(person).name, password.text, session)
    }

    Connections {
        target: sddm
        function onLoginFailed() {
            root.busy = false
            root.message = root.words.wrong
            password.text = ""
            shake.restart()
            password.forceActiveFocus()
        }
    }

    Image {
        anchors.fill: parent
        source: config.background ? "file://" + config.background : ""
        fillMode: Image.PreserveAspectCrop
        sourceSize.height: root.height
        asynchronous: true
        opacity: status === Image.Ready ? 1 : 0
        Behavior on opacity { NumberAnimation { duration: 500 } }
    }

    // Keeps white text readable on any picture.
    Rectangle {
        anchors.fill: parent
        gradient: Gradient {
            GradientStop { position: 0.0; color: "#59000000" }
            GradientStop { position: 0.45; color: "#1a000000" }
            GradientStop { position: 1.0; color: "#a6000000" }
        }
    }

    component Words: Text {
        color: "white"
        font.family: root.language === "ja" ? "Noto Sans CJK JP" : "Noto Sans CJK KR"
        font.pixelSize: 13 * root.s
        renderType: Text.NativeRendering
    }

    // The messages of a starting Linux lead into the screen. It works without.
    Loader { id: intro; anchors.fill: parent; z: 1000; source: "Boot.qml" }
    readonly property real arrive: intro.item ? Math.max(0, (intro.item.progress - 0.4) / 0.6) : 1

    // The time, above everything else.
    Column {
        opacity: root.arrive
        transform: Translate { y: (1 - root.arrive) * 40 * root.s }
        anchors.horizontalCenter: parent.horizontalCenter
        y: 74 * root.s
        visible: !panel.shown || root.height > root.width

        Words {
            id: day
            anchors.horizontalCenter: parent.horizontalCenter
            font.pixelSize: 19 * root.s
            font.weight: Font.Medium
        }
        Words {
            id: clock
            anchors.horizontalCenter: parent.horizontalCenter
            font.pixelSize: 88 * root.s
            font.weight: Font.DemiBold
            lineHeight: 0.95
        }
        Timer {
            interval: 1000
            repeat: true
            running: true
            triggeredOnStart: true
            onTriggered: {
                var now = new Date()
                clock.text = Qt.formatTime(now, "H:mm")
                day.text = now.toLocaleDateString(Qt.locale(), root.words.date)
            }
        }
    }

    Column {
        id: form
        anchors.horizontalCenter: parent.horizontalCenter
        y: (panel.shown ? root.height - panel.height - height - 24 * root.s : 478 * root.s + (root.height - 800 * root.s) * 0.6)
        spacing: 9 * root.s
        opacity: root.arrive
        transform: Translate { y: (1 - root.arrive) * 40 * root.s }
        Behavior on y { NumberAnimation { duration: 220; easing.type: Easing.OutCubic } }

        // Everybody who can log in; with one person just that one.
        Row {
            anchors.horizontalCenter: parent.horizontalCenter
            spacing: 22 * root.s

            Repeater {
                id: people
                model: userModel

                Item {
                    readonly property string name: model.name
                    readonly property string title: model.realName || model.name
                    readonly property bool chosen: index === root.person
                    width: 72 * root.s
                    height: width
                    opacity: chosen ? 1 : 0.5
                    scale: chosen ? 1 : 0.8
                    Behavior on opacity { NumberAnimation { duration: 150 } }
                    Behavior on scale { NumberAnimation { duration: 150 } }

                    Rectangle {
                        anchors.fill: parent
                        radius: width / 2
                        gradient: Gradient {
                            GradientStop { position: 0; color: "#e3e4e8" }
                            GradientStop { position: 1; color: "#a3a5ad" }
                        }
                    }
                    Text {
                        anchors.centerIn: parent
                        text: title.charAt(0).toUpperCase()
                        color: "#4b4d55"
                        font.family: "Noto Sans CJK KR"
                        font.pixelSize: 32 * root.s
                        font.weight: Font.DemiBold
                    }
                    MouseArea {
                        anchors.fill: parent
                        onClicked: {
                            root.person = index
                            root.message = ""
                            password.text = ""
                            password.forceActiveFocus()
                        }
                    }
                }
            }
        }

        Words {
            anchors.horizontalCenter: parent.horizontalCenter
            text: people.count > root.person && people.itemAt(root.person) ? people.itemAt(root.person).title : ""
            font.pixelSize: 16 * root.s
            font.weight: Font.DemiBold
        }

        Rectangle {
            id: field
            width: 226 * root.s
            height: 34 * root.s
            anchors.horizontalCenter: parent.horizontalCenter
            radius: height / 2
            color: "#40ffffff"
            border.width: Math.max(1, root.s)
            border.color: password.activeFocus ? "#80ffffff" : "#33ffffff"
            transform: Translate { id: side }

            SequentialAnimation {
                id: shake
                loops: 2
                NumberAnimation { target: side; property: "x"; to: 9 * root.s; duration: 45 }
                NumberAnimation { target: side; property: "x"; to: -9 * root.s; duration: 90 }
                NumberAnimation { target: side; property: "x"; to: 0; duration: 45 }
            }

            TextInput {
                id: password
                anchors { fill: parent; leftMargin: 16 * root.s; rightMargin: 38 * root.s }
                verticalAlignment: TextInput.AlignVCenter
                color: "white"
                selectionColor: "#66ffffff"
                font.pixelSize: 13 * root.s
                echoMode: TextInput.Password
                passwordCharacter: "●"
                inputMethodHints: Qt.ImhHiddenText | Qt.ImhSensitiveData | Qt.ImhNoPredictiveText | Qt.ImhNoAutoUppercase
                clip: true
                focus: true
                enabled: !root.busy
                onAccepted: root.login()
                onTextEdited: root.message = ""
                Keys.onEscapePressed: text = ""
            }
            Words {
                anchors { left: parent.left; leftMargin: 16 * root.s; verticalCenter: parent.verticalCenter }
                text: root.words.password
                opacity: 0.65
                visible: password.text.length === 0
            }

            // The arrow, for a finger or a mouse.
            Rectangle {
                anchors { right: parent.right; rightMargin: 4 * root.s; verticalCenter: parent.verticalCenter }
                width: 26 * root.s
                height: width
                radius: width / 2
                color: press.pressed ? "#66ffffff" : "#33ffffff"
                opacity: password.text.length > 0 ? 1 : 0
                Behavior on opacity { NumberAnimation { duration: 120 } }

                Icon { anchors.centerIn: parent; width: 14 * root.s; path: "M4 12 H20 M13 5 L20 12 L13 19" }
                MouseArea { id: press; anchors.fill: parent; onClicked: root.login() }
            }
        }

        Words {
            anchors.horizontalCenter: parent.horizontalCenter
            height: 18 * root.s
            font.pixelSize: 12 * root.s
            opacity: 0.85
            text: root.message || (lock.capsLock ? root.words.caps : "")
        }
    }

    // SDDM tells about the lock keys under this name.
    QtObject {
        id: lock
        readonly property bool capsLock: keyboard.capsLock
    }

    // Line drawings on a grid of 24, like the ones in the boot menu.
    component Icon: Item {
        id: icon
        property string path
        height: width
        Shape {
            width: 24
            height: 24
            scale: icon.width / 24
            transformOrigin: Item.TopLeft
            preferredRendererType: Shape.CurveRenderer
            ShapePath {
                strokeColor: "white"
                strokeWidth: 1.7
                fillColor: "transparent"
                capStyle: ShapePath.RoundCap
                joinStyle: ShapePath.RoundJoin
                PathSvg { path: icon.path }
            }
        }
    }

    component Action: Item {
        id: action
        property string title
        property string path
        signal chosen()
        width: 76 * root.s
        height: 46 * root.s
        opacity: touch.pressed ? 0.5 : touch.containsMouse || activeFocus ? 1 : 0.8
        activeFocusOnTab: true
        Keys.onReturnPressed: chosen()
        Keys.onSpacePressed: chosen()

        Icon { anchors.horizontalCenter: parent.horizontalCenter; width: 21 * root.s; path: action.path }
        Words { anchors { horizontalCenter: parent.horizontalCenter; bottom: parent.bottom } text: action.title; font.pixelSize: 11 * root.s }
        MouseArea { id: touch; anchors.fill: parent; hoverEnabled: true; onClicked: action.chosen() }
    }

    Row {
        anchors { horizontalCenter: parent.horizontalCenter; bottom: parent.bottom; bottomMargin: 30 * root.s }
        spacing: 12 * root.s
        visible: !panel.shown
        opacity: root.arrive

        Action {
            visible: sddm.canSuspend
            title: root.words.sleep
            path: "M20 14.5 A8.5 8.5 0 1 1 9.5 4 A6.8 6.8 0 0 0 20 14.5 Z"
            onChosen: sddm.suspend()
        }
        Action {
            visible: sddm.canReboot
            title: root.words.restart
            path: "M19.5 12 A7.5 7.5 0 1 1 16.5 6 M16.8 2.4 V6.3 H12.9"
            onChosen: sddm.reboot()
        }
        Action {
            visible: sddm.canPowerOff
            title: root.words.off
            path: "M12 3.5 V11.5 M7.4 6.2 A7.6 7.6 0 1 0 16.6 6.2"
            onChosen: sddm.powerOff()
        }
    }

    // Which desktop starts. Only there when there is a choice.
    Words {
        anchors { left: parent.left; bottom: parent.bottom; margins: 24 * root.s }
        visible: sessions.count > 1 && !panel.shown
        opacity: pick.pressed ? 0.5 : 0.75
        text: sessions.count > root.session && sessions.itemAt(root.session) ? sessions.itemAt(root.session).title : ""
        font.pixelSize: 12 * root.s
        MouseArea {
            id: pick
            anchors { fill: parent; margins: -12 * root.s }
            onClicked: root.session = (root.session + 1) % sessions.count
        }
    }
    Repeater {
        id: sessions
        model: sessionModel
        Item { readonly property string title: model.name }
    }

    Item {
        anchors { right: parent.right; bottom: panel.top; margins: 20 * root.s }
        width: 34 * root.s
        height: width
        visible: panel.status === Loader.Ready
        opacity: board.pressed ? 0.5 : 0.8
        Icon {
            anchors.centerIn: parent
            width: 24 * root.s
            path: "M3.5 6.5 H20.5 V17.5 H3.5 Z M7 10 H7.1 M10.3 10 H10.4 M13.6 10 H13.7 M16.9 10 H17 M8 14 H16"
        }
        MouseArea {
            id: board
            anchors.fill: parent
            onClicked: {
                panel.shown = !panel.shown
                password.forceActiveFocus()
                if (panel.shown)
                    Qt.inputMethod.show()
            }
        }
    }

    Loader {
        id: panel
        property bool shown: false
        width: Math.min(root.width, 1000 * root.s)
        anchors.horizontalCenter: parent.horizontalCenter
        y: shown ? root.height - height : root.height
        source: "Keyboard.qml"
        Behavior on y { NumberAnimation { duration: 220; easing.type: Easing.OutCubic } }
    }

    Component.onCompleted: password.forceActiveFocus()
}
