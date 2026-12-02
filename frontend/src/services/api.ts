
export async function getHealth(): Promise<string> {
  const response = await fetch('/health')
  return response.text()
}