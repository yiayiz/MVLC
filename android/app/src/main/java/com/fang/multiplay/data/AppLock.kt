package com.fang.multiplay.data

import android.content.Context
import android.content.SharedPreferences
import java.security.MessageDigest
import java.util.UUID

/** 应用锁：4 位 PIN 加盐 SHA-256 保存，不存明文。 */
object AppLock {
    private const val PREFS = "multiplay_lock"
    private const val KEY_HASH = "pin_hash"
    private const val KEY_SALT = "pin_salt"

    private lateinit var prefs: SharedPreferences

    fun init(context: Context) {
        prefs = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
    }

    fun isSet(): Boolean = !prefs.getString(KEY_HASH, null).isNullOrEmpty()

    fun setPin(pin: String) {
        val salt = UUID.randomUUID().toString()
        prefs.edit().putString(KEY_SALT, salt).putString(KEY_HASH, hash(pin, salt)).apply()
    }

    fun clear() {
        prefs.edit().remove(KEY_HASH).remove(KEY_SALT).apply()
    }

    fun verify(pin: String): Boolean {
        val salt = prefs.getString(KEY_SALT, null) ?: return false
        val h = prefs.getString(KEY_HASH, null) ?: return false
        return h == hash(pin, salt)
    }

    private fun hash(pin: String, salt: String): String {
        val md = MessageDigest.getInstance("SHA-256")
        val bytes = md.digest("$salt:$pin".toByteArray(Charsets.UTF_8))
        return bytes.joinToString("") { "%02x".format(it) }
    }
}
