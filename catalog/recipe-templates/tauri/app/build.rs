use std::{env, fs, path::PathBuf};

// Tauri exige une icône binaire ; le gabarit texte la recrée uniquement dans OUT_DIR.
const ICON: &[u8] = &[
    137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0,
    0, 0, 31, 21, 196, 137, 0, 0, 0, 13, 73, 68, 65, 84, 120, 156, 99, 112, 138, 89, 253, 31, 0, 4,
    118, 2, 73, 88, 185, 202, 71, 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130,
];

fn main() {
    let output = PathBuf::from(env::var_os("OUT_DIR").expect("OUT_DIR absent"));
    let png = output.join("frameforge-icon.png");
    let ico = output.join("frameforge-icon.ico");
    fs::write(&png, ICON).expect("Écriture de l'icône PNG impossible");
    let mut ico_data = vec![0, 0, 1, 0, 1, 0, 1, 1, 0, 0, 1, 0, 32, 0];
    ico_data.extend_from_slice(&(ICON.len() as u32).to_le_bytes());
    ico_data.extend_from_slice(&22u32.to_le_bytes());
    ico_data.extend_from_slice(ICON);
    fs::write(&ico, ico_data).expect("Écriture de l'icône ICO impossible");

    let mut config: serde_json::Value = env::var("TAURI_CONFIG")
        .map(|value| serde_json::from_str(&value).expect("TAURI_CONFIG invalide"))
        .unwrap_or_else(|_| serde_json::json!({}));
    // La macro Tauri reçoit les chemins générés sans modifier la configuration du projet.
    config["bundle"]["icon"] = serde_json::json!([png, ico]);
    println!("cargo:rustc-env=TAURI_CONFIG={config}");
    tauri_build::try_build(
        tauri_build::Attributes::new()
            .windows_attributes(tauri_build::WindowsAttributes::new().window_icon_path(ico)),
    )
    .expect("Préparation Tauri impossible");
}
