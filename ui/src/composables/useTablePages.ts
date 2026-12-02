import { computed, ref, watch } from 'vue'

export type PageSize = 10 | 50 | 100 | 'all'

export function useTablePages<T>(rows: () => T[]) {
  const size = ref<PageSize>(10)
  const page = ref(1)
  const pageCount = computed(() => size.value === 'all' ? 1 : Math.max(1, Math.ceil(rows().length / size.value)))
  const offset = computed(() => size.value === 'all' ? 0 : (page.value - 1) * size.value)
  const items = computed(() => size.value === 'all' ? rows() : rows().slice(offset.value, offset.value + size.value))
  watch(size, () => { page.value = 1 })
  watch(pageCount, count => { page.value = Math.min(page.value, count) })
  return { size, page, offset, items }
}
