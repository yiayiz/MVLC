package com.fang.multiplay.source

import android.util.Xml
import com.fang.multiplay.data.MediaEntry
import com.fang.multiplay.data.ServerConfig
import okhttp3.Credentials
import okhttp3.HttpUrl
import okhttp3.HttpUrl.Companion.toHttpUrlOrNull
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.xmlpull.v1.XmlPullParser
import java.io.IOException
import java.io.InputStream
import java.net.URLDecoder
import java.net.URLEncoder
import java.security.SecureRandom
import java.security.cert.X509Certificate
import java.text.SimpleDateFormat
import java.util.Locale
import java.util.TimeZone
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLContext
import javax.net.ssl.TrustManager
import javax.net.ssl.X509TrustManager

class WebDavClient(val config: ServerConfig) {

    private val client: OkHttpClient by lazy { buildClient(config) }

    fun list(path: String): List<MediaEntry> {
        val dirUrl = dirUrl(path)
        val body = """<?xml version="1.0" encoding="utf-8"?>
<d:propfind xmlns:d="DAV:"><d:prop><d:resourcetype/><d:getcontentlength/><d:getlastmodified/><d:displayname/></d:prop></d:propfind>"""
        val builder = Request.Builder()
            .url(dirUrl)
            .method("PROPFIND", body.toRequestBody("application/xml; charset=utf-8".toMediaType()))
            .header("Depth", "1")
        if (config.username.isNotEmpty()) {
            builder.header("Authorization", Credentials.basic(config.username, config.password, Charsets.UTF_8))
        }
        client.newCall(builder.build()).execute().use { resp ->
            if (!resp.isSuccessful) {
                throw IOException("WebDAV 返回 ${resp.code} ${resp.message}")
            }
            val stream = resp.body?.byteStream() ?: throw IOException("WebDAV 空响应")
            return parseMultiStatus(stream, dirUrl, path)
        }
    }

    fun dirUrl(path: String): String {
        val base = config.rootUrl.trimEnd('/')
        val p = path.trim('/')
        return if (p.isEmpty()) "$base/" else "$base/" + p.split('/').joinToString("/") { encodeSegment(it) } + "/"
    }

    fun fileUrl(path: String): String {
        val base = config.rootUrl.trimEnd('/')
        val p = path.trim('/')
        return "$base/" + p.split('/').joinToString("/") { encodeSegment(it) }
    }

    private fun encodeSegment(s: String): String =
        URLEncoder.encode(s, "UTF-8").replace("+", "%20")

    private fun parseMultiStatus(stream: InputStream, baseUrl: String, currentPath: String): List<MediaEntry> {
        val parser = Xml.newPullParser()
        parser.setFeature(XmlPullParser.FEATURE_PROCESS_NAMESPACES, true)
        parser.setInput(stream, "UTF-8")
        val baseHttp = baseUrl.toHttpUrlOrNull() ?: throw IOException("无效地址: $baseUrl")
        val basePathEncoded = baseHttp.encodedPath.trimEnd('/')
        val result = ArrayList<MediaEntry>()

        var inResponse = false
        var href: String? = null
        var isCollection = false
        var length = -1L
        var modified = 0L
        var displayName: String? = null

        var event = parser.eventType
        while (event != XmlPullParser.END_DOCUMENT) {
            when (event) {
                XmlPullParser.START_TAG -> {
                    when (parser.name.lowercase()) {
                        "response" -> {
                            inResponse = true
                            href = null
                            isCollection = false
                            length = -1L
                            modified = 0L
                            displayName = null
                        }
                        "href" -> if (inResponse) href = parser.nextText().trim()
                        "collection" -> if (inResponse) isCollection = true
                        "getcontentlength" -> if (inResponse) {
                            length = parser.nextText().trim().toLongOrNull() ?: -1L
                        }
                        "getlastmodified" -> if (inResponse) {
                            modified = parseHttpDate(parser.nextText().trim())
                        }
                        "displayname" -> if (inResponse) {
                            displayName = parser.nextText().trim()
                        }
                    }
                }
                XmlPullParser.END_TAG -> {
                    if (inResponse && parser.name.equals("response", ignoreCase = true)) {
                        inResponse = false
                        val h = href
                        if (!h.isNullOrEmpty()) {
                            val resolved = resolveHref(baseHttp, h)
                            if (resolved != null) {
                                val encPath = resolved.encodedPath.trimEnd('/')
                                val relEnc = if (encPath.startsWith(basePathEncoded)) {
                                    encPath.substring(basePathEncoded.length).trim('/')
                                } else {
                                    null
                                }
                                if (!relEnc.isNullOrEmpty()) {
                                    val relPath = relEnc.split('/').joinToString("/") { decodeSegment(it) }
                                    val name = displayName?.takeIf { it.isNotEmpty() }
                                        ?: relPath.substringAfterLast('/')
                                    val dir = isCollection || h.endsWith("/")
                                    result.add(
                                        MediaEntry(
                                            name = name,
                                            path = relPath,
                                            isDirectory = dir,
                                            size = length,
                                            lastModified = modified,
                                            sourceId = config.id,
                                            uri = if (dir) null else android.net.Uri.parse(resolved.toString()),
                                            isVideo = !dir && VideoFiles.isVideo(name)
                                        )
                                    )
                                }
                            }
                        }
                    }
                }
            }
            event = parser.next()
        }
        return result.sortedWith(compareBy<MediaEntry> { !it.isDirectory }.thenBy { it.name.lowercase() })
    }

    private fun resolveHref(base: HttpUrl, href: String): HttpUrl? {
        base.resolve(href)?.let { return it }
        base.resolve(href.replace(" ", "%20"))?.let { return it }
        val sb = StringBuilder()
        for (ch in href) {
            if (ch.code > 127 || ch == ' ') {
                sb.append(URLEncoder.encode(ch.toString(), "UTF-8").replace("+", "%20"))
            } else {
                sb.append(ch)
            }
        }
        return base.resolve(sb.toString())
    }

    private fun decodeSegment(s: String): String = try {
        URLDecoder.decode(s, "UTF-8")
    } catch (e: Exception) {
        s
    }

    private fun parseHttpDate(text: String): Long {
        if (text.isEmpty()) return 0L
        return try {
            val fmt = SimpleDateFormat("EEE, dd MMM yyyy HH:mm:ss zzz", Locale.US)
            fmt.timeZone = TimeZone.getTimeZone("GMT")
            fmt.parse(text)?.time ?: 0L
        } catch (e: Exception) {
            0L
        }
    }

    companion object {
        fun buildClient(config: ServerConfig): OkHttpClient {
            val b = OkHttpClient.Builder()
                .connectTimeout(15, TimeUnit.SECONDS)
                .readTimeout(30, TimeUnit.SECONDS)
                .writeTimeout(30, TimeUnit.SECONDS)
                .followRedirects(true)
                .followSslRedirects(true)
                .retryOnConnectionFailure(true)
            if (config.trustAllCerts) {
                try {
                    val tm = object : X509TrustManager {
                        override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) {}
                        override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) {}
                        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
                    }
                    val ctx = SSLContext.getInstance("TLS")
                    ctx.init(null, arrayOf<TrustManager>(tm), SecureRandom())
                    b.sslSocketFactory(ctx.socketFactory, tm)
                    b.hostnameVerifier { _, _ -> true }
                } catch (_: Exception) {
                }
            }
            return b.build()
        }
    }
}
