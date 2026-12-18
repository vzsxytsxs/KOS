package org.thekos.phone

import org.json.JSONArray
import org.json.JSONObject

// org.json's similar() isn't in Android's JSONObject, which the compiler now sees first: the same check with the API both have.
internal fun JSONObject.sameJson(other: JSONObject?): Boolean =
    other != null && length() == other.length() && keys().asSequence().all { other.has(it) && sameValue(get(it), other.get(it)) }

private fun JSONArray.sameJson(other: JSONArray): Boolean =
    length() == other.length() && (0 until length()).all { sameValue(get(it), other.get(it)) }

private fun sameValue(a: Any?, b: Any?): Boolean = when {
    a is JSONObject && b is JSONObject -> a.sameJson(b)
    a is JSONArray && b is JSONArray -> a.sameJson(b)
    a is Number && b is Number -> a.toDouble() == b.toDouble()
    else -> a == b
}
