import { useMutation, useQueryClient } from "@tanstack/react-query"
import { apiPost } from "./client"
import type { Post } from "../types"

export function useAppreciation(postId: string, queryKey: unknown[]) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (accessToken: string) =>
      apiPost<void>(`/posts/${postId}/appreciate`, {}, accessToken),
    onMutate: async () => {
      await queryClient.cancelQueries({ queryKey })
      const previous = queryClient.getQueryData<Post[]>(queryKey)
      queryClient.setQueryData<Post[]>(queryKey, (old = []) =>
        old.map(p =>
          p.id === postId ? { ...p, appreciationCount: p.appreciationCount + 1 } : p
        )
      )
      return { previous }
    },
    onError: (_err, _vars, context) => {
      if (context?.previous) {
        queryClient.setQueryData(queryKey, context.previous)
      }
    },
  })
}
