//! Puts the parts of WinUI the window needs next to the program, so that
//! nothing has to be installed first, and gives the program its icon.

fn main() {
    windows_reactor_setup::as_self_contained();

    let icon = "../LinuxDeploy.Engine/Assets/LinuxDeploy.ico";
    println!("cargo:rerun-if-changed={icon}");
    println!("cargo:rerun-if-changed=../LinuxDeploy.Engine/Localization/Strings");
    let mut resource = winresource::WindowsResource::new();
    resource.set_icon(icon).set("ProductName", "LinuxDeploy").set("FileDescription", "LinuxDeploy");
    resource.compile().expect("the icon is added to the program");
}
