import { useEffect, useState } from 'react'

// Returns the value only after it has stopped changing for `delayMs`.
// Typing "website" sends 1 search request instead of 7.
export function useDebouncedValue<T>(value: T, delayMs = 300): T {
  const [debounced, setDebounced] = useState(value)

  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delayMs)
    return () => clearTimeout(timer)
  }, [value, delayMs])

  return debounced
}