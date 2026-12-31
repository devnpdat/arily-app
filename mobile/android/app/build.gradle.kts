import java.util.Properties
import java.io.FileInputStream

plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

// Khoá ký release đặt NGOÀI repo (vd ~/.ssh/keys/arily-upload.jks); đường dẫn + mật khẩu nằm trong
// android/key.properties (đã gitignore, mẫu: key.properties.example). Build release mà thiếu/ thiếu khoá
// trong file này thì FAIL, trừ khi đặt ARILY_ALLOW_DEBUG_SIGNING=1 (chỉ để build thử, ký bằng khoá debug).
val keystoreProperties = Properties()
val keystorePropertiesFile = rootProject.file("key.properties")
if (keystorePropertiesFile.exists()) {
    FileInputStream(keystorePropertiesFile).use { keystoreProperties.load(it) }
}

val requiredSigningKeys = listOf("storeFile", "storePassword", "keyAlias", "keyPassword")
val missingSigningKeys = requiredSigningKeys.filter { keystoreProperties.getProperty(it).isNullOrBlank() }
val releaseStoreFile = keystoreProperties.getProperty("storeFile")
    ?.takeIf { it.isNotBlank() }
    ?.let { file(it) } // đường dẫn tương đối tính từ android/app, như bản cũ
val hasReleaseSigning = missingSigningKeys.isEmpty() && releaseStoreFile?.exists() == true
val allowDebugSigning = System.getenv("ARILY_ALLOW_DEBUG_SIGNING") == "1"
val isReleaseBuild = gradle.startParameter.taskNames.any { it.contains("release", ignoreCase = true) }

if (isReleaseBuild && !hasReleaseSigning) {
    val reason = when {
        !keystorePropertiesFile.exists() -> "không tìm thấy ${keystorePropertiesFile.path}"
        missingSigningKeys.isNotEmpty() -> "key.properties thiếu: ${missingSigningKeys.joinToString()}"
        else -> "storeFile trong key.properties không tồn tại: ${releaseStoreFile?.path}"
    }
    if (allowDebugSigning) {
        logger.warn("CẢNH BÁO: $reason. ARILY_ALLOW_DEBUG_SIGNING=1 nên bản release ký bằng KHOÁ DEBUG (không nộp store được).")
    } else {
        throw GradleException(
            """
            |Không thể ký bản release Android: $reason.
            |Cách sửa:
            |  1. cp mobile/android/key.properties.example mobile/android/key.properties
            |  2. Điền storeFile (đường dẫn tuyệt đối tới .jks), storePassword, keyAlias, keyPassword.
            |     Tạo khoá: xem docs/ops/release-mobile.md mục 2.1.
            |Chỉ build thử (ký bằng khoá debug, KHÔNG nộp store): đặt ARILY_ALLOW_DEBUG_SIGNING=1.
            """.trimMargin()
        )
    }
}

android {
    namespace = "vn.arily.arily_mobile"
    compileSdk = flutter.compileSdkVersion
    ndkVersion = flutter.ndkVersion

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        // TODO: Specify your own unique Application ID (https://developer.android.com/studio/build/application-id.html).
        applicationId = "vn.arily.arily_mobile"
        // You can update the following values to match your application needs.
        // For more information, see: https://flutter.dev/to/review-gradle-config.
        minSdk = flutter.minSdkVersion
        targetSdk = flutter.targetSdkVersion
        versionCode = flutter.versionCode
        versionName = flutter.versionName
    }

    signingConfigs {
        if (hasReleaseSigning) {
            create("release") {
                keyAlias = keystoreProperties.getProperty("keyAlias")
                keyPassword = keystoreProperties.getProperty("keyPassword")
                storeFile = releaseStoreFile
                storePassword = keystoreProperties.getProperty("storePassword")
            }
        }
    }

    buildTypes {
        release {
            // Chỉ rơi về debug khi không build release, hoặc đã cho phép bằng ARILY_ALLOW_DEBUG_SIGNING=1 (xem trên).
            signingConfig = if (hasReleaseSigning)
                signingConfigs.getByName("release")
            else
                signingConfigs.getByName("debug")
        }
    }
}

kotlin {
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
    }
}

flutter {
    source = "../.."
}
