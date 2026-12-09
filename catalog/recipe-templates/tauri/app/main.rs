#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

fn main() {
    tauri::Builder::default()
        .run(tauri::generate_context!())
        .expect("Impossible de démarrer l'application Tauri");
}

#[cfg(test)]
mod tests {
    #[test]
    fn frontend_uses_local_styles_without_scripts() {
        let html = include_str!("../../ui/index.html");
        assert!(html.contains("href=\"style.css\""));
        assert!(!html.contains("<script"));
        assert!(!html.contains("https://"));
        assert!(!html.contains("http://"));
    }
}
