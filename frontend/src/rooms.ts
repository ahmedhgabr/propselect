/** Square metres from two sides in metres, or null while they are not both usable. */
export const roomArea = (length: number | null, width: number | null) =>
  length !== null && width !== null && length > 0 && width > 0 ? Math.round(length * width * 100) / 100 : null
