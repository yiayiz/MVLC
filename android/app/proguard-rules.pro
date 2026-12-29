# Keep smbj / BouncyCastle-free JCE path and OkHttp
-dontwarn javax.security.auth.**
-dontwarn org.slf4j.**
-keep class com.hierynomus.** { *; }
-keep class net.engio.mbassy.** { *; }
-keep class org.bouncycastle.** { *; }
-dontwarn org.bouncycastle.**
